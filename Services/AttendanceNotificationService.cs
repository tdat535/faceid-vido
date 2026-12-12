// =====================================================
// AttendanceNotificationService.cs - Tự động phát Notification sang Vercel + Forward punch sang EMS
// =====================================================

using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Services;

    public class AttendanceNotificationService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly HttpClient _httpClient;
    private readonly EmsPunchQueueService _emsPunchQueue;
    private static readonly string LogPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");
    private const string NotiApiUrl = "https://noti-backend-eight.vercel.app/api/notifications/send";

    public AttendanceNotificationService(IServiceProvider serviceProvider, EmsPunchQueueService emsPunchQueue)
    {
        _serviceProvider = serviceProvider;
        _emsPunchQueue = emsPunchQueue;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <summary>
    /// </summary> 
    public async Task ProcessAttendanceAsync(string pin, DateTime scanTime, int verifyMode)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Tự động bật HasFace = true nếu chấm công bằng khuôn mặt (15 hoặc 200)
            if (verifyMode == 15 || verifyMode == 200)
            {
                var userUpdate = await db.Users.FirstOrDefaultAsync(u => u.Pin == pin);
                if (userUpdate != null && !userUpdate.HasFace)
                {
                    userUpdate.HasFace = true;
                    await db.SaveChangesAsync();
                }
            }

            // Tự động lưu bản ghi điểm danh vào MySQL (tránh sót log khi khởi động lại)
            try
            {
                var exists = await db.AttendanceRecords.AnyAsync(r => r.Pin == pin && r.Timestamp == scanTime);
                if (!exists)
                {
                    db.AttendanceRecords.Add(new AttendanceRecordEntity
                    {
                        Pin = pin,
                        Timestamp = scanTime,
                        VerifyMode = verifyMode,
                        DeviceIp = "TCP-REALTIME",
                        CreatedAt = DateTime.Now
                    });
                    await db.SaveChangesAsync();
                }
            }
            catch { }

            // Tự động cập nhật BẢNG CHẤM CÔNG CÁN BỘ / GV nếu người quẹt là Cán bộ / GV
            try
            {
                // Chỉ so khớp đúng Mã PIN thực tế trên máy quét (e.Pin == pin)
                // TUYỆT ĐỐI không so khớp e.Id để tránh trùng số thứ tự ID với mã PIN ngắn của Sinh Viên!
                var matchedEmployees = await db.Employees
                    .Where(e => e.Enabled && e.Pin == pin)
                    .ToListAsync();

                foreach (var emp in matchedEmployees)
                {
                    await RecordEmployeeTimesheetAsync(db, emp, scanTime);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TIMESHEET-ERROR] Loi cap nhat bang cham cong PIN {pin}: {ex.Message}");
            }

            // Tra cứu thông tin sinh viên từ MySQL
            var user = await db.Users.FirstOrDefaultAsync(u => u.Pin == pin);
            string mssv = user?.Mssv ?? pin;
            string name = user?.Name ?? $"Học sinh {pin}";

            string timeStr = scanTime.ToString("HH:mm:ss dd/MM/yyyy");
            string title = "✅ Điểm danh thành công!";
            string msg = $"Sinh viên {name} (MSSV: {mssv}) vừa điểm danh bằng khuôn mặt vào lúc {timeStr}.";

            var payload = new
            {
                title = title,
                msg = msg,
                // Chỉ gửi cho đúng sinh viên vừa điểm danh (theo hocVienId = MSSV)
                tokens = new[]
                {
                    new { hocVienId = mssv }
                },
                data = new
                {
                    type = "ATTENDANCE_REALTIME",
                    pin = pin,
                    mssv = mssv,
                    name = name,
                    scanTime = scanTime.ToString("yyyy-MM-ddTHH:mm:ss")
                }
            };

            string jsonPayload = JsonSerializer.Serialize(payload);
            var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(NotiApiUrl, content);
            byte[] resBytes = await response.Content.ReadAsByteArrayAsync();
            string resStr = Encoding.UTF8.GetString(resBytes);

            string logLine = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] [NOTI-PUSH] Status: {(int)response.StatusCode} | PIN: {pin} | Name: {name} | Response: {resStr}\n";
            Console.WriteLine(logLine);
            try { System.IO.File.AppendAllText(LogPath, logLine, Encoding.UTF8); } catch { }

            // ---- Đưa punch vào queue, sẽ gửi batch sang EMS mỗi 30 giây ----
            _emsPunchQueue.Enqueue(pin, scanTime);
        }
        catch (Exception ex)
        {
            string errLine = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] [NOTI-PUSH-ERROR] Loi gui thong bao diem danh cho PIN {pin}: {ex.Message}\n";
            Console.WriteLine(errLine);
            try { System.IO.File.AppendAllText(LogPath, errLine, Encoding.UTF8); } catch { }
        }
    }

    /// <summary>
    /// Ghi nhận hoặc cập nhật lượt chấm công của Cán bộ / GV vào bảng employee_timesheets
    /// </summary>
    public static async Task RecordEmployeeTimesheetAsync(AppDbContext db, EmployeeEntity emp, DateTime scanTime)
    {
        DateTime targetDate = scanTime.Date;
        string sched = emp.ScheduleType?.Trim() ?? "Standard";
        if (emp.Department.Contains("Bảo Vệ", StringComparison.OrdinalIgnoreCase)) sched = "BaoVe";
        if (emp.Department.Contains("Tạp Vụ", StringComparison.OrdinalIgnoreCase)) sched = "TapVu";

        // Đặc thù ca Bảo Vệ 24h (6h sáng hôm nay vào ca -> 6h sáng hôm sau ra ca):
        // Nếu quẹt vào buổi sáng (trước 11h), kiểm tra ca hôm qua đã có quẹt vào chưa để chốt giờ Ra cho ca hôm qua
        if (sched == "BaoVe" && scanTime.Hour < 11)
        {
            var yesterday = targetDate.AddDays(-1);
            var yRecord = await db.EmployeeTimesheets.FirstOrDefaultAsync(t => t.EmployeeId == emp.Id && t.WorkDate == yesterday);

            // Trường hợp 1: Ca hôm qua có vào và chưa có giờ Ra -> Lần quẹt sáng nay chính là giờ RA (giao ca 6h) của ca hôm qua!
            if (yRecord != null && !string.IsNullOrEmpty(yRecord.V1) && string.IsNullOrEmpty(yRecord.R1))
            {
                yRecord.R1 = scanTime.ToString("HH:mm");
                yRecord.WorkDay = 1.0;
                yRecord.Status = "DuCong";
                yRecord.StatusText = "Đủ công (24h)";
                yRecord.UpdatedAt = DateTime.Now;

                // Thêm log ra vào Punches hôm qua
                var yPunches = new List<string>();
                if (!string.IsNullOrWhiteSpace(yRecord.Punches))
                {
                    try { yPunches = JsonSerializer.Deserialize<List<string>>(yRecord.Punches) ?? new List<string>(); } catch { }
                }
                string pTime = scanTime.ToString("HH:mm:ss") + " (+1d)";
                if (!yPunches.Contains(pTime)) yPunches.Add(pTime);
                yRecord.Punches = JsonSerializer.Serialize(yPunches);

                await db.SaveChangesAsync();
                return; // Giao ca hôm qua xong thì về nghỉ, không mở ca mới cho hôm nay
            }

            // Trường hợp 2: Ca hôm qua đã vừa quẹt ra sáng nay rồi mà quẹt lại trong buổi sáng (quẹt kép trước 11h)
            if (yRecord != null && !string.IsNullOrEmpty(yRecord.V1) && !string.IsNullOrEmpty(yRecord.R1) && yRecord.UpdatedAt.Date == targetDate)
            {
                // Cập nhật lại giờ Ra mới nhất cho ca hôm qua
                yRecord.R1 = scanTime.ToString("HH:mm");
                yRecord.UpdatedAt = DateTime.Now;
                await db.SaveChangesAsync();
                return; // Không mở ca mới cho hôm nay
            }
        }

        var record = await db.EmployeeTimesheets.FirstOrDefaultAsync(t => t.EmployeeId == emp.Id && t.WorkDate == targetDate);
        if (record == null)
        {
            record = new EmployeeTimesheetEntity
            {
                EmployeeId = emp.Id,
                Pin = emp.Pin,
                Name = emp.Name,
                Department = emp.Department,
                ScheduleType = sched,
                WorkDate = targetDate,
                DayOfWeek = GetDayOfWeekVN(targetDate.DayOfWeek),
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            db.EmployeeTimesheets.Add(record);
        }

        // Đọc danh sách punches hiện có
        var punches = new List<string>();
        if (!string.IsNullOrWhiteSpace(record.Punches))
        {
            try { punches = JsonSerializer.Deserialize<List<string>>(record.Punches) ?? new List<string>(); } catch { }
        }

        string timeStr = scanTime.ToString("HH:mm:ss");
        if (!punches.Contains(timeStr))
        {
            punches.Add(timeStr);
            punches.Sort();
        }
        record.Punches = JsonSerializer.Serialize(punches);

        // Tính toán v1, r1, v2, r2, work_day, status
        CalculateShift(record, punches, sched);
        record.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync();
    }

    public static void CalculateShift(EmployeeTimesheetEntity record, List<string> punches, string sched)
    {
        if (punches.Count == 0)
        {
            record.Status = "Vang";
            record.StatusText = "Vắng";
            record.WorkDay = 0;
            return;
        }

        if (sched == "BaoVe")
        {
            record.V1 = punches[0].Substring(0, 5);
            if (string.IsNullOrEmpty(record.R1))
            {
                record.WorkDay = 0.5;
                record.Status = "DangTruc";
                record.StatusText = "Đang trực 24h (chờ giao ca 6h sáng mai)";
            }
            else
            {
                record.WorkDay = 1.0;
                record.Status = "DuCong";
                record.StatusText = "Đủ công (24h)";
            }
        }
        else if (sched == "TapVu")
        {
            // Ca làm việc Tạp Vụ chuẩn (4 lượt / ngày):
            //   Vào 1: Sáng ~6h (quẹt đầu tiên trước 09:00)
            //   Ra 1:  Tan ca sáng ~10h (khoảng 09:00 - 11:00)
            //   Vào 2: Bắt đầu ca chiều ~12h (thường đến sớm từ 11:00)
            //   Ra 2:  Tan ca chiều ~16h / 17h (từ 14:30 trở đi)
            var times = punches.Select(p => TimeSpan.Parse(p.Substring(0, 8))).OrderBy(t => t).ToList();

            record.V1 = record.R1 = record.V2 = record.R2 = null;

            // 1. Vào 1: Lần quẹt đầu tiên trước 09:00 sáng
            var v1List = times.Where(t => t < new TimeSpan(9, 0, 0)).ToList();
            if (v1List.Count > 0) record.V1 = v1List[0].ToString(@"hh\:mm");

            // 4. Ra 2: Lần quẹt cuối cùng từ 14:30 chiều trở đi
            var r2List = times.Where(t => t >= new TimeSpan(14, 30, 0)).ToList();
            if (r2List.Count > 0) record.R2 = r2List[^1].ToString(@"hh\:mm");

            // Khoảng giữa: Từ 09:00 đến 14:30 (Bao gồm Tan ca sáng ~10h và Vào ca chiều ~11h-12h)
            var midTimes = times.Where(t => t >= new TimeSpan(9, 0, 0) && t < new TimeSpan(14, 30, 0)).ToList();
            if (midTimes.Count == 1)
            {
                // Chỉ quẹt 1 lần: Nếu trước 10:45 tính là Ra 1 (ca sáng), từ 10:45 trở đi tính là Vào 2 (ca chiều)
                if (midTimes[0] < new TimeSpan(10, 45, 0))
                    record.R1 = midTimes[0].ToString(@"hh\:mm");
                else
                    record.V2 = midTimes[0].ToString(@"hh\:mm");
            }
            else if (midTimes.Count >= 2)
            {
                var firstMid = midTimes[0];
                var lastMid = midTimes[^1];

                // Nếu 2 lần quẹt cách nhau từ 15 phút trở lên: Chắc chắn gồm 1 đợt Ra 1 và 1 đợt Vào 2!
                if ((lastMid - firstMid).TotalMinutes >= 15)
                {
                    // Nhóm Ra 1: Các lượt quẹt gần firstMid (< 15 phút) và trước 11:15
                    var r1Group = midTimes.Where(t => (t - firstMid).TotalMinutes < 15 && t < new TimeSpan(11, 15, 0)).ToList();
                    // Nhóm Vào 2: Các lượt quẹt sau đó
                    var v2Group = midTimes.Where(t => !r1Group.Contains(t)).ToList();

                    if (r1Group.Count > 0) record.R1 = r1Group[^1].ToString(@"hh\:mm");
                    if (v2Group.Count > 0) record.V2 = v2Group[0].ToString(@"hh\:mm");
                }
                else
                {
                    // Quẹt đúp liên tiếp dưới 15 phút
                    if (firstMid < new TimeSpan(10, 45, 0))
                        record.R1 = lastMid.ToString(@"hh\:mm");
                    else
                        record.V2 = firstMid.ToString(@"hh\:mm");
                }
            }

            bool morningOk = record.V1 != null && record.R1 != null;
            bool afternoonOk = record.V2 != null && record.R2 != null;
            int count = new[] { record.V1, record.R1, record.V2, record.R2 }.Count(x => x != null);

            record.WorkDay = (morningOk ? 0.5 : 0) + (afternoonOk ? 0.5 : 0);
            if (morningOk && afternoonOk)
            {
                record.Status = "DuCong";
                record.StatusText = "Đủ công (4 lượt)";
            }
            else if (record.WorkDay == 0.5)
            {
                record.Status = "NuaCong";
                var missing = new List<string>();
                if (record.V1 == null) missing.Add("Vào 1 (6h)");
                if (record.R1 == null) missing.Add("Ra 1 (10h)");
                if (record.V2 == null) missing.Add("Vào 2 (12h)");
                if (record.R2 == null) missing.Add("Ra 2 (16h)");
                record.StatusText = $"Nửa công ({count}/4 lượt - thiếu {string.Join(", ", missing)})";
            }
            else
            {
                // Mới quẹt 1 lượt vào hoặc chưa hoàn thành ca nào (0 công)
                record.Status = "ChuaQuetVe";
                var missing = new List<string>();
                if (record.V1 == null) missing.Add("Vào 1 (6h)");
                if (record.R1 == null) missing.Add("Ra 1 (10h)");
                if (record.V2 == null) missing.Add("Vào 2 (12h)");
                if (record.R2 == null) missing.Add("Ra 2 (16h)");
                record.StatusText = $"Chưa quẹt về ({count}/4 lượt - thiếu {string.Join(", ", missing)})";
            }
        }
        else
        {
            record.V1 = punches[0].Substring(0, 5);
            var firstTime = TimeSpan.Parse(punches[0]);
            bool isLate = firstTime > new TimeSpan(7, 35, 0);

            if (punches.Count == 1)
            {
                record.WorkDay = 0.5;
                if (isLate) { record.Status = "DiTre"; record.StatusText = "Đi trễ (1 lượt)"; }
                else { record.Status = "NuaCong"; record.StatusText = "Chưa quẹt về"; }
            }
            else
            {
                record.R1 = punches[^1].Substring(0, 5);
                record.WorkDay = 1.0;
                if (isLate) { record.Status = "DiTre"; record.StatusText = "Đi trễ (Đủ công)"; }
                else { record.Status = "DuCong"; record.StatusText = "Đúng giờ (1 công)"; }
            }
        }
    }

    private static string GetDayOfWeekVN(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "Hai",
        DayOfWeek.Tuesday => "Ba",
        DayOfWeek.Wednesday => "Tư",
        DayOfWeek.Thursday => "Năm",
        DayOfWeek.Friday => "Sáu",
        DayOfWeek.Saturday => "Bảy",
        DayOfWeek.Sunday => "CN",
        _ => ""
    };
}
