// =====================================================
// AttendanceNotificationService.cs - Tự động phát Notification sang Vercel + Forward punch sang EMS
// =====================================================

using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ZKFaceAPI.Data;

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
    /// Xá»­ lÃ½ gá»­i thÃ´ng bÃ¡o Ä‘áº©y (FCM/Vercel) khi nháº­n dáº¡ng khuÃ´n máº·t thÃ nh cÃ´ng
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
}
