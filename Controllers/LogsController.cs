// =====================================================
// LogsController.cs - Attendance logs
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ZKFaceAPI.Services;
using System.Collections.Generic;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LogsController : ControllerBase
{
    private readonly ZKService _zk;
    private readonly IMemoryCache _cache;
    public LogsController(ZKService zk, IMemoryCache cache)
    {
        _zk = zk;
        _cache = cache;
    }

    /// <summary>GET /api/logs — Lấy tất cả bản ghi chấm công</summary>
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? date = null)
    {
        // if (!_zk.IsConnected)
        //     return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
        try
        {
            var logs = _cache.Get<List<ZKFaceAPI.Services.AttendanceLog>>("LatestLogs");
            if (logs == null)
            {
                // Nếu Background Service chưa kịp lấy dữ liệu (Server vừa khởi động),
                // trả về mảng rỗng ngay lập tức để không bị đứng chờ dẫn đến Timeout trên App.
                // Vài giây sau Background Service sẽ tự động cập nhật cache.
                logs = new List<ZKFaceAPI.Services.AttendanceLog>();
            }
            else
            {
                // Tối ưu hóa: Chỉ lấy log của ngày hôm nay (hoặc ngày được yêu cầu)
                // để tránh App Flutter/React tải toàn bộ lịch sử điểm danh (rất nặng và chậm)
                if (date != "all")
                {
                    DateTime targetDate = DateTime.Today;
                    if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, out var parsed))
                    {
                        targetDate = parsed.Date;
                    }
                    logs = logs.Where(l => l.Timestamp.Date == targetDate).ToList();
                }
            }
            return Ok(new { success = true, count = logs.Count, data = logs });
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
