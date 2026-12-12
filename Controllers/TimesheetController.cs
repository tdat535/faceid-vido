// =====================================================
// Controllers/TimesheetController.cs — Tính toán & Xuất Bảng chấm công Cán bộ / Giảng viên
// Đọc trực tiếp từ bảng lưu trữ `employee_timesheets` trong MySQL
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;
using ZKFaceAPI.Services;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TimesheetController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<TimesheetController> _logger;

    public TimesheetController(AppDbContext db, ILogger<TimesheetController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/timesheet/daily?date=2026-11-16&department=all&search=
    /// Bảng chấm công chi tiết theo ngày cho Cán bộ / Giảng viên (Đọc từ bảng employee_timesheets)
    /// </summary>
    [HttpGet("daily")]
    public async Task<IActionResult> GetDailyTimesheet(
        [FromQuery] string? date,
        [FromQuery] string? department,
        [FromQuery] string? search)
    {
        try
        {
            DateTime targetDate;
            if (!DateTime.TryParse(date, out targetDate))
            {
                targetDate = DateTime.Today;
            }
            targetDate = targetDate.Date;

            var empQuery = _db.Employees.Where(e => e.Enabled);
            if (!string.IsNullOrWhiteSpace(department) && department != "all")
            {
                empQuery = empQuery.Where(e => e.Department == department);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                empQuery = empQuery.Where(e => e.Name.Contains(s) || e.Pin.Contains(s) || e.Id.ToString().Contains(s));
            }

            var employees = await empQuery
                .OrderBy(e => e.Id)
                .ToListAsync();

            if (employees.Count == 0)
            {
                return Ok(new
                {
                    success = true,
                    date = targetDate.ToString("yyyy-MM-dd"),
                    dayOfWeek = GetDayOfWeekVN(targetDate.DayOfWeek),
                    summary = new { total = 0, present = 0, late = 0, absent = 0 },
                    data = new List<object>()
                });
            }

            // Đọc bảng chấm công đã lưu trong DB cho ngày này
            var empIds = employees.Select(e => e.Id).ToList();
            var timesheets = await _db.EmployeeTimesheets
                .Where(t => t.WorkDate == targetDate && empIds.Contains(t.EmployeeId))
                .ToListAsync();

            // Đọc thêm bản ghi ngày hôm qua (để xác định Bảo Vệ đang trong ngày nghỉ ca trực 24h)
            var yesterdayDate = targetDate.AddDays(-1);
            var yesterdayTimesheets = await _db.EmployeeTimesheets
                .Where(t => t.WorkDate == yesterdayDate && empIds.Contains(t.EmployeeId))
                .ToDictionaryAsync(t => t.EmployeeId);

            var timesheetMap = timesheets.ToDictionary(t => t.EmployeeId);

            int presentCount = 0;
            int lateCount = 0;
            int absentCount = 0;

            var list = new List<DailyEmployeeTimesheetDto>();
            int stt = 1;

            foreach (var emp in employees)
            {
                string sched = emp.ScheduleType?.Trim() ?? "Standard";
                if (emp.Department.Contains("Bảo Vệ", StringComparison.OrdinalIgnoreCase)) sched = "BaoVe";
                if (emp.Department.Contains("Tạp Vụ", StringComparison.OrdinalIgnoreCase)) sched = "TapVu";

                if (timesheetMap.TryGetValue(emp.Id, out var ts))
                {
                    var punchesList = new List<string>();
                    if (!string.IsNullOrWhiteSpace(ts.Punches))
                    {
                        try { punchesList = JsonSerializer.Deserialize<List<string>>(ts.Punches) ?? new List<string>(); } catch { }
                    }

                    if (ts.Status == "DiTre") lateCount++;
                    if (ts.Status == "Vang") absentCount++;
                    else presentCount++;

                    list.Add(new DailyEmployeeTimesheetDto
                    {
                        Stt = stt++,
                        Id = emp.Id.ToString(),
                        Code = emp.Id.ToString(),
                        Pin = emp.Pin,
                        Name = emp.Name,
                        Department = emp.Department,
                        ScheduleType = sched,
                        V1 = ts.V1 ?? "",
                        R1 = ts.R1 ?? "",
                        V2 = ts.V2 ?? "",
                        R2 = ts.R2 ?? "",
                        WorkDay = ts.WorkDay,
                        Status = ts.Status,
                        StatusText = ts.StatusText,
                        Punches = punchesList
                    });
                }
                else
                {
                    bool isOffDutyGuard = false;
                    if (sched == "BaoVe" && yesterdayTimesheets.TryGetValue(emp.Id, out var yTs) && !string.IsNullOrEmpty(yTs.V1))
                    {
                        isOffDutyGuard = true;
                    }

                    if (!isOffDutyGuard) absentCount++;

                    list.Add(new DailyEmployeeTimesheetDto
                    {
                        Stt = stt++,
                        Id = emp.Id.ToString(),
                        Code = emp.Id.ToString(),
                        Pin = emp.Pin,
                        Name = emp.Name,
                        Department = emp.Department,
                        ScheduleType = sched,
                        V1 = "",
                        R1 = "",
                        V2 = "",
                        R2 = "",
                        WorkDay = 0.0,
                        Status = isOffDutyGuard ? "NghiCa" : "Vang",
                        StatusText = isOffDutyGuard ? "Nghỉ sau ca trực 24h" : "Chưa quẹt",
                        Punches = new List<string>()
                    });
                }
            }

            return Ok(new
            {
                success = true,
                date = targetDate.ToString("yyyy-MM-dd"),
                dayOfWeek = GetDayOfWeekVN(targetDate.DayOfWeek),
                summary = new
                {
                    total = employees.Count,
                    present = presentCount,
                    late = lateCount,
                    absent = absentCount
                },
                data = list
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi lấy bảng công ngày");
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>
    /// POST /api/timesheet/recalculate?date=2026-11-28 — Tính lại công cho ngày được chọn dựa trên nhật ký quẹt mới nhất
    /// </summary>
    [HttpPost("recalculate")]
    public async Task<IActionResult> RecalculateTimesheet([FromQuery] string? date)
    {
        try
        {
            DateTime targetDate = DateTime.Today;
            if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, out DateTime parsedDate))
            {
                targetDate = parsedDate.Date;
            }

            var timesheets = await _db.EmployeeTimesheets
                .Where(t => t.WorkDate == targetDate)
                .ToListAsync();

            var employees = await _db.Employees.ToDictionaryAsync(e => e.Id);

            int updatedCount = 0;
            foreach (var ts in timesheets)
            {
                if (string.IsNullOrWhiteSpace(ts.Punches)) continue;
                List<string> punches;
                try { punches = JsonSerializer.Deserialize<List<string>>(ts.Punches) ?? new List<string>(); }
                catch { continue; }

                if (punches.Count == 0) continue;

                string sched = "Standard";
                if (employees.TryGetValue(ts.EmployeeId, out var emp))
                {
                    sched = emp.ScheduleType?.Trim() ?? "Standard";
                    if (emp.Department.Contains("Bảo Vệ", StringComparison.OrdinalIgnoreCase)) sched = "BaoVe";
                    if (emp.Department.Contains("Tạp Vụ", StringComparison.OrdinalIgnoreCase)) sched = "TapVu";
                }

                AttendanceNotificationService.CalculateShift(ts, punches, sched);
                ts.UpdatedAt = DateTime.Now;
                updatedCount++;
            }

            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = $"Đã tính lại công thành công cho {updatedCount} nhân viên ngày {targetDate:dd/MM/yyyy}!" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = $"Lỗi tính lại bảng công: {ex.Message}" });
        }
    }

    /// <summary>
    /// GET /api/timesheet/monthly?month=11&year=2026&department=all
    /// Bảng chấm công chi tiết theo tháng cho cán bộ / GV (Đọc từ bảng employee_timesheets)
    /// </summary>
    [HttpGet("monthly")]
    public async Task<IActionResult> GetMonthlyTimesheet(
        [FromQuery] int? month,
        [FromQuery] int? year,
        [FromQuery] string? department)
    {
        try
        {
            int targetMonth = month ?? DateTime.Now.Month;
            int targetYear = year ?? DateTime.Now.Year;

            if (targetMonth < 1 || targetMonth > 12)
                return BadRequest(new { success = false, message = "Tháng không hợp lệ (1-12)" });

            int daysInMonth = DateTime.DaysInMonth(targetYear, targetMonth);
            var startDate = new DateTime(targetYear, targetMonth, 1);
            var endDate = new DateTime(targetYear, targetMonth, daysInMonth);

            var empQuery = _db.Employees.Where(e => e.Enabled);
            if (!string.IsNullOrWhiteSpace(department) && department != "all")
            {
                empQuery = empQuery.Where(e => e.Department == department);
            }

            var employees = await empQuery
                .OrderBy(e => e.Id)
                .ToListAsync();

            if (employees.Count == 0)
            {
                return Ok(new
                {
                    success = true,
                    month = targetMonth,
                    year = targetYear,
                    daysInMonth = daysInMonth,
                    data = new List<object>()
                });
            }

            var empIds = employees.Select(e => e.Id).ToList();
            var timesheets = await _db.EmployeeTimesheets
                .Where(t => t.WorkDate >= startDate && t.WorkDate <= endDate && empIds.Contains(t.EmployeeId))
                .ToListAsync();

            var grouped = timesheets.GroupBy(t => t.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());

            var result = new List<EmployeeTimesheetDto>();
            int stt = 1;

            foreach (var emp in employees)
            {
                var days = new List<DayTimesheetDto>();
                double totalWorkDays = 0;
                string sched = emp.ScheduleType?.Trim() ?? "Standard";
                if (emp.Department.Contains("Bảo Vệ", StringComparison.OrdinalIgnoreCase)) sched = "BaoVe";
                if (emp.Department.Contains("Tạp Vụ", StringComparison.OrdinalIgnoreCase)) sched = "TapVu";

                var empDays = grouped.TryGetValue(emp.Id, out var tsList) ? tsList : new List<EmployeeTimesheetEntity>();
                var dayMap = empDays.ToDictionary(x => x.WorkDate.Day);

                for (int d = 1; d <= daysInMonth; d++)
                {
                    var currentDate = new DateTime(targetYear, targetMonth, d);
                    string dayOfWeek = GetDayOfWeekVN(currentDate.DayOfWeek);

                    string v1 = "", r1 = "", v2 = "", r2 = "";
                    double dayWork = 0;

                    if (dayMap.TryGetValue(d, out var dRecord))
                    {
                        v1 = dRecord.V1 ?? "";
                        r1 = dRecord.R1 ?? "";
                        v2 = dRecord.V2 ?? "";
                        r2 = dRecord.R2 ?? "";
                        dayWork = dRecord.WorkDay;
                    }

                    totalWorkDays += dayWork;

                    days.Add(new DayTimesheetDto
                    {
                        Day = d,
                        DayOfWeek = dayOfWeek,
                        V1 = v1,
                        R1 = r1,
                        V2 = v2,
                        R2 = r2,
                        WorkDay = dayWork
                    });
                }

                result.Add(new EmployeeTimesheetDto
                {
                    Stt = stt++,
                    Id = emp.Id.ToString(),
                    Code = emp.Id.ToString(),
                    Pin = emp.Pin,
                    Name = emp.Name,
                    Department = emp.Department,
                    ScheduleType = sched,
                    TotalWorkDays = Math.Round(totalWorkDays, 2),
                    Days = days
                });
            }

            return Ok(new
            {
                success = true,
                month = targetMonth,
                year = targetYear,
                daysInMonth = daysInMonth,
                count = result.Count,
                data = result
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi tính toán bảng công tháng");
            return StatusCode(500, new { success = false, message = ex.Message });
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

public class EmployeeTimesheetDto
{
    public int Stt { get; set; }
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string ScheduleType { get; set; } = "";
    public double TotalWorkDays { get; set; }
    public List<DayTimesheetDto> Days { get; set; } = new();
}

public class DayTimesheetDto
{
    public int Day { get; set; }
    public string DayOfWeek { get; set; } = "";
    public string V1 { get; set; } = "";
    public string R1 { get; set; } = "";
    public string V2 { get; set; } = "";
    public string R2 { get; set; } = "";
    public double WorkDay { get; set; }
}

public class DailyEmployeeTimesheetDto
{
    public int Stt { get; set; }
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string ScheduleType { get; set; } = "";
    public string V1 { get; set; } = "";
    public string R1 { get; set; } = "";
    public string V2 { get; set; } = "";
    public string R2 { get; set; } = "";
    public double WorkDay { get; set; }
    public string Status { get; set; } = "";
    public string StatusText { get; set; } = "";
    public List<string> Punches { get; set; } = new();
}
