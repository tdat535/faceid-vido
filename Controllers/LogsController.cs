// =====================================================
// LogsController.cs - Attendance logs
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ZKFaceAPI.Data;
using ZKFaceAPI.Services;
using System.Collections.Generic;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LogsController : ControllerBase
{
    private readonly ZKService _zk;
    private readonly IMemoryCache _cache;
    private readonly AppDbContext _db;

    public LogsController(ZKService zk, IMemoryCache cache, AppDbContext db)
    {
        _zk = zk;
        _cache = cache;
        _db = db;
    }

    /// <summary>GET /api/logs — Lấy bản ghi chấm công từ MySQL (hỗ trợ date=YYYY-MM-DD, month=YYYY-MM hoặc date=all)</summary>
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? date = null, [FromQuery] string? month = null, [FromQuery] string? limit = null)
    {
        try
        {
            List<ZKFaceAPI.Services.AttendanceLog> logs = new();

            try
            {
                var query = _db.AttendanceRecords.AsNoTracking();

                if (!string.IsNullOrWhiteSpace(month) &&
                    DateTime.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var monthStart))
                {
                    var monthEnd = monthStart.AddMonths(1);
                    query = query.Where(r => r.Timestamp >= monthStart && r.Timestamp < monthEnd);
                }
                else if (date != "all")
                {
                    DateTime targetDate = DateTime.Today;
                    if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, out var parsed))
                    {
                        targetDate = parsed.Date;
                    }

                    var nextDate = targetDate.AddDays(1);
                    query = query.Where(r => r.Timestamp >= targetDate && r.Timestamp < nextDate);
                }
                else if (limit != "all")
                {
                    // Khi lấy "all", lấy 5.000 bản ghi mới nhất để bảo vệ server và trình duyệt
                    query = query.Take(5000);
                }

                logs = query.OrderByDescending(r => r.Timestamp).Select(r => new ZKFaceAPI.Services.AttendanceLog
                {
                    Pin = r.Pin,
                    Timestamp = r.Timestamp,
                    InOutMode = r.InOutMode,
                    VerifyMode = r.VerifyMode
                }).ToList();

                // Lọc bỏ trùng lặp nếu có 2 bản ghi cùng 1 giây (ví dụ Mode 255 và Mode 0 từ 2 máy khác nhau)
                logs = logs.GroupBy(l => new { l.Pin, l.Timestamp })
                           .Select(g => g.First())
                           .OrderByDescending(l => l.Timestamp)
                           .ToList();
            }
            catch
            {
                // Dự phòng: Nếu kết nối DB có sự cố, đọc từ RAM Cache
                logs = _cache.Get<List<ZKFaceAPI.Services.AttendanceLog>>("LatestLogs") ?? new List<ZKFaceAPI.Services.AttendanceLog>();
                if (!string.IsNullOrWhiteSpace(month) &&
                    DateTime.TryParseExact(month.Trim() + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var monthStart))
                {
                    var monthEnd = monthStart.AddMonths(1);
                    logs = logs.Where(l => l.Timestamp >= monthStart && l.Timestamp < monthEnd).ToList();
                }
                else if (date != "all")
                {
                    DateTime targetDate = DateTime.Today;
                    if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, out var parsed))
                    {
                        targetDate = parsed.Date;
                    }
                    logs = logs.Where(l => l.Timestamp.Date == targetDate).ToList();
                }
            }

            return Ok(new { 
                success = true, 
                count = logs.Count, 
                data = logs
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>DELETE /api/logs — Xóa toàn bộ bản ghi chấm công trên thiết bị</summary>
    [HttpDelete]
    public IActionResult ClearAll()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
        bool ok = _zk.ClearAttendanceLogs();
        return Ok(new { success = ok, message = ok ? "Đã xóa toàn bộ bản ghi chấm công" : "Xóa thất bại" });
    }

    /// <summary>POST /api/logs/test-noti — Bắn thông báo điểm danh thử nghiệm sang Vercel Notification Server</summary>
    [HttpPost("test-noti")]
    public async Task<IActionResult> TestNoti([FromServices] AttendanceNotificationService noti, [FromQuery] string pin = "8816329")
    {
        await noti.ProcessAttendanceAsync(pin, DateTime.Now, 15);
        return Ok(new { success = true, message = $"Đã phát thông báo điểm danh thử nghiệm cho PIN {pin} sang https://noti-backend-eight.vercel.app" });
    }
}
