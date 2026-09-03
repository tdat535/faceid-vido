using Microsoft.AspNetCore.Mvc;
using ZKFaceAPI.Services;
using System.IO;
using Microsoft.Extensions.Caching.Memory;
using System.Collections.Generic;
using System.Linq;

namespace ZKFaceAPI.Controllers;

[ApiController]
public class IclockController : ControllerBase
{
    [HttpGet("/")]
    public IActionResult RootPing()
    {
        return Content("OK", "text/plain");
    }

    private readonly ADMSQueueService _queueService;
    private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;
    private readonly AttendanceNotificationService _notiService;

    public IclockController(ADMSQueueService queueService, Microsoft.Extensions.Caching.Memory.IMemoryCache cache, AttendanceNotificationService notiService)
    {
        _queueService = queueService;
        _cache = cache;
        _notiService = notiService;
    }

    private static readonly object _fileLock = new object();
    private static void AppendLogToFile(string logMessage)
    {
        try
        {
            var logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");
            lock (_fileLock)
            {
                System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {logMessage}\n");
            }
        }
        catch { }
    }

    /// <summary>
    /// Bước 1: Máy chấm công khởi tạo kết nối (Handshake)
    /// </summary>
    [HttpGet("/iclock/cdata")]
    public IActionResult Init([FromQuery] string? SN)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }
        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-HELLO] SN={SN} IP={ip}");
        return Content("OK", "text/plain");
    }

    /// <summary>
    /// Bước 2: Máy chấm công gửi dữ liệu (Log, User, Face) lên server
    /// </summary>
    [HttpPost("/iclock/cdata")]
    public async Task<IActionResult> UploadData([FromQuery] string? SN, [FromQuery] string? table)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }

        using (StreamReader reader = new StreamReader(Request.Body))
        {
            string body = await reader.ReadToEndAsync();
            
            // LOG TẤT CẢ các request từ máy (để debug)
            AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-IN] SN={SN} IP={ip} table={table} bodyLen={body.Length}");
            if (body.Length > 0 && body.Length <= 500)
                AppendLogToFile($"  Body: {body.Substring(0, Math.Min(500, body.Length))}");

            if (!string.IsNullOrEmpty(SN) && !string.IsNullOrEmpty(body))
            {
                var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    string trimmedLine = line.Trim();
                    string safeTable = table ?? "";
                    
                    // Xử lý BIODATA (Khuôn mặt Visible Light - Face 10.0/12.0)
                    // Đảm bảo không nhầm lẫn với tham số cấu hình như BioDataSupport trong table options
                    bool isBioData = safeTable.Equals("BIODATA", StringComparison.OrdinalIgnoreCase) ||
                                     trimmedLine.StartsWith("BIODATA ", StringComparison.OrdinalIgnoreCase) ||
                                     trimmedLine.StartsWith("BIODATA\t", StringComparison.OrdinalIgnoreCase) ||
                                     (trimmedLine.IndexOf(" BIODATA ", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isBioData)
                    {
                        // Đảm bảo payload bắt đầu bằng BIODATA
                        string payload = trimmedLine;
                        if (!payload.StartsWith("BIODATA", StringComparison.OrdinalIgnoreCase))
                        {
                            int idx = payload.IndexOf("BIODATA ", StringComparison.OrdinalIgnoreCase);
                            if (idx < 0) idx = payload.IndexOf("BIODATA\t", StringComparison.OrdinalIgnoreCase);
                            if (idx > 0) payload = payload.Substring(idx);
                        }
                        
                        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-SYNC] Phat hien khuon mat (BIODATA) cho PIN {payload.Split('\t').FirstOrDefault(x => x.StartsWith("Pin="))}. Dang broadcast...");
                        
                        string cmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE {payload}";
                        _queueService.BroadcastCommand(cmd, excludeSn: SN);
                        AppendLogToFile($"  [ADMS-SYNC] Da day lenh: {cmd.Substring(0, Math.Min(100, cmd.Length))}...");
                    }
                    // Xử lý biophoto (dự phòng cho dòng cũ)
                    else if (safeTable.IndexOf("biophoto", StringComparison.OrdinalIgnoreCase) >= 0 && trimmedLine.Contains("PIN=") && trimmedLine.Contains("Content="))
                    {
                        string cmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE biophoto {trimmedLine}";
                        _queueService.BroadcastCommand(cmd, excludeSn: SN);
                    }
                    // Xử lý thông tin người dùng (USER) từ bảng user hoặc OPERLOG
                    else if (trimmedLine.Contains("USER PIN=") || trimmedLine.Contains("USER\tPIN="))
                    {
                        // Lọc lấy đoạn payload bắt đầu bằng USER PIN=
                        string payload = trimmedLine;
                        int idx1 = payload.IndexOf("USER PIN=", StringComparison.OrdinalIgnoreCase);
                        int idx2 = payload.IndexOf("USER\tPIN=", StringComparison.OrdinalIgnoreCase);
                        int startIdx = Math.Max(idx1, idx2);
                        if (startIdx >= 0)
                        {
                            payload = payload.Substring(startIdx);
                            AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-SYNC] Phat hien thong tin nhan vien (USER). Dang broadcast...");
                            
                            // Đổi tên bảng từ USER (khi nhận) sang userinfo (khi gửi) để máy hiểu được
                            if (payload.StartsWith("USER ", StringComparison.OrdinalIgnoreCase) || payload.StartsWith("USER\t", StringComparison.OrdinalIgnoreCase))
                            {
                                payload = "userinfo" + payload.Substring(4);
                            }
                            
                            string cmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE {payload}";
                            _queueService.BroadcastCommand(cmd, excludeSn: SN);
                            AppendLogToFile($"  [ADMS-SYNC] Da day lenh: {cmd.Substring(0, Math.Min(100, cmd.Length))}...");
                        }
                    }
                    else if (safeTable.Equals("ATTLOG", StringComparison.OrdinalIgnoreCase))
                    {
                        var parts = trimmedLine.Split('\t');
                        if (parts.Length >= 4)
                        {
                            string pin = parts[0];
                            if (DateTime.TryParse(parts[1], out DateTime timestamp))
                            {
                                int.TryParse(parts[2], out int inOutMode);
                                int.TryParse(parts[3], out int verifyMode);

                                var log = new ZKFaceAPI.Services.AttendanceLog
                                {
                                    Pin = pin,
                                    Timestamp = timestamp,
                                    InOutMode = inOutMode,
                                    VerifyMode = verifyMode
                                };

                                var logs = _cache.Get<List<ZKFaceAPI.Services.AttendanceLog>>("LatestLogs") ?? new List<ZKFaceAPI.Services.AttendanceLog>();
                                
                                if (!logs.Any(l => l.Pin == pin && l.Timestamp == timestamp))
                                {
                                    logs.Add(log);
                                    _cache.Set("LatestLogs", logs);

                                    // Bắn Notification cho lượt điểm danh mới
                                    _ = _notiService.ProcessAttendanceAsync(pin, timestamp, verifyMode);
                                    AppendLogToFile($"  [ADMS-ATTLOG] Da luu diem danh PIN={pin} luc {timestamp:yyyy-MM-dd HH:mm:ss}");
                                }
                            }
                        }
                    }
                    else
                    {
                        // Log các log khác
                        if (safeTable.IndexOf("operlog", StringComparison.OrdinalIgnoreCase) < 0)
                            AppendLogToFile($"  [ADMS-OTHER] table={safeTable} noi dung: {trimmedLine.Substring(0, Math.Min(200, trimmedLine.Length))}");
                    }
                }
            }
        }
        return Content("OK", "text/plain");
    }

    /// <summary>
    /// Bước 3: Máy chấm công "hỏi thăm" xem server có lệnh gì cần thực thi không
    /// </summary>
    [HttpGet("/iclock/getrequest")]
    public IActionResult GetRequest([FromQuery] string? SN)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }

        if (string.IsNullOrEmpty(SN)) return Content("OK", "text/plain");

        var cmd = _queueService.DequeueCommand(SN);
        if (!string.IsNullOrEmpty(cmd))
        {
            AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-CMD] Day lenh xuong may {SN}: {cmd.Substring(0, Math.Min(150, cmd.Length))}...");
            return Content(cmd + "\n", "text/plain");
        }
        
        // Log moi 30 giay 1 lan de tranh spam (khi khong co lenh)
        // AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ADMS-POLL] SN={SN} -> OK (no command)");
        return Content("OK", "text/plain");
    }

    /// <summary>
    /// Bước 4: Máy chấm công báo cáo kết quả sau khi thực thi lệnh
    /// </summary>
    [HttpPost("/iclock/devicecmd")]
    public async Task<IActionResult> DeviceCmd([FromQuery] string? SN)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }

        using (StreamReader reader = new StreamReader(Request.Body))
        {
            string body = await reader.ReadToEndAsync();
            if (!body.Contains("Return=0")) // Chỉ log lỗi
            {
                AppendLogToFile($"[ADMS] Ket qua lenh tu may {SN}: {body}");
            }
        }
        return Content("OK", "text/plain");
    }
}
