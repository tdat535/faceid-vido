using Microsoft.AspNetCore.Mvc;
using ZKFaceAPI.Services;
using System.IO;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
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
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ZKService _zk;

    public IclockController(ADMSQueueService queueService, Microsoft.Extensions.Caching.Memory.IMemoryCache cache, AttendanceNotificationService notiService, IServiceScopeFactory scopeFactory, ZKService zk)
    {
        _queueService = queueService;
        _cache = cache;
        _notiService = notiService;
        _scopeFactory = scopeFactory;
        _zk = zk;
    }

    private IEnumerable<string> GetKnownDeviceSns()
    {
        try
        {
            var status = _zk.GetAllDevicesStatus();
            if (status == null) return Enumerable.Empty<string>();
            return status
                .Where(d => d.info != null && !string.IsNullOrWhiteSpace(d.info.SerialNumber))
                .Select(d => d.info!.SerialNumber!)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }
        catch { return Enumerable.Empty<string>(); }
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
    /// Trả về cấu hình bật BioPhotoFun=1 & UserPic/BioPhoto trong TransFlag để khi đăng ký mặt ở .33 máy tự đẩy ảnh JPG lên Server
    /// </summary>
    [HttpGet("/iclock/cdata")]
    public IActionResult Init([FromQuery] string? SN, [FromQuery] string? options)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }
        AppendLogToFile($"[ADMS-HELLO] SN={SN} IP={ip} options={options}");

        if (!string.IsNullOrEmpty(SN) && !string.IsNullOrEmpty(options))
        {
            string handshake =
                $"GET OPTION FROM: {SN}\n" +
                "ATTLOGStamp=9999\n" +
                "OPERLOGStamp=9999\n" +
                "ATTPHOTOStamp=9999\n" +
                "BIODATAStamp=9999\n" +
                "BIOPHOTOStamp=9999\n" +
                "ErrorDelay=30\n" +
                "Delay=5\n" +
                "TransTimes=00:00;14:05\n" +
                "TransInterval=1\n" +
                "TransFlag=110111101111\n" +
                "Realtime=1\n" +
                "Encrypt=0\n" +
                "BioPhotoFun=1\n" +
                "BioDataFun=1\n" +
                "ServerVer=2.4.1\n";
            return Content(handshake, "text/plain");
        }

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
                    bool isBioData = (safeTable.Equals("BIODATA", StringComparison.OrdinalIgnoreCase) && trimmedLine.IndexOf("Tmp=", StringComparison.OrdinalIgnoreCase) >= 0) ||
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
                            else payload = "BIODATA " + payload;
                        }

                        if (SN.Equals("2145251301666", StringComparison.OrdinalIgnoreCase))
                        {
                            AppendLogToFile($"[ADMS-SYNC] Bo qua BIODATA tu may doi cu {SN} (tranh xung dot MajorVer=39).");
                        }
                        else
                        {
                            int queued = _queueService.CacheAndBroadcastBiodata(SN, payload, GetKnownDeviceSns());
                            string pinTag = payload.Split(new[] { '\t', ' ' }).FirstOrDefault(x => x.StartsWith("Pin=", StringComparison.OrdinalIgnoreCase)) ?? "";
                            AppendLogToFile($"[ADMS-SYNC] Nhan BIODATA tu {SN} ({pinTag}) -> Cache={_queueService.CachedBiodataCount}, da xep hang cho {queued} may khac.");
                        }
                    }
                    // Xử lý biophoto / userpic (ảnh chân dung JPG đẩy lên khi đăng ký mặt -> tự động bắn sang máy đời cũ .219 MB80SL)
                    else if ((safeTable.IndexOf("biophoto", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              safeTable.IndexOf("userpic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              trimmedLine.StartsWith("BIOPHOTO ", StringComparison.OrdinalIgnoreCase) ||
                              trimmedLine.StartsWith("USERPIC ", StringComparison.OrdinalIgnoreCase)) &&
                             trimmedLine.IndexOf("Content=", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string bioBody = trimmedLine;
                        if (bioBody.StartsWith("BIOPHOTO ", StringComparison.OrdinalIgnoreCase) || bioBody.StartsWith("BIOPHOTO\t", StringComparison.OrdinalIgnoreCase))
                            bioBody = bioBody.Substring(9).TrimStart();
                        else if (bioBody.StartsWith("USERPIC ", StringComparison.OrdinalIgnoreCase) || bioBody.StartsWith("USERPIC\t", StringComparison.OrdinalIgnoreCase))
                            bioBody = bioBody.Substring(8).TrimStart();

                        // Nếu máy gửi định dạng USERPIC (pin=... size=... content=...) thì chuẩn hóa sang biophoto Type=9 cho MB80SL
                        if (bioBody.IndexOf("Type=", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            string uPin = "", uContent = "";
                            foreach (var part in bioBody.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                if (part.StartsWith("Pin=", StringComparison.OrdinalIgnoreCase)) uPin = part.Substring(4);
                                else if (part.StartsWith("Content=", StringComparison.OrdinalIgnoreCase)) uContent = part.Substring(8);
                            }
                            if (!string.IsNullOrEmpty(uPin) && !string.IsNullOrEmpty(uContent))
                            {
                                int rawLen = uContent.Length;
                                try { rawLen = Convert.FromBase64String(uContent).Length; } catch { }
                                bioBody = $"PIN={uPin}\tType=9\tSize={rawLen}\tContent={uContent}";
                            }
                        }

                        if (!SN.Equals("2145251301666", StringComparison.OrdinalIgnoreCase))
                        {
                            string cmd = $"C:{_queueService.NextCommandId()}:DATA UPDATE biophoto {bioBody}";
                            _queueService.EnqueueCommand("2145251301666", cmd);
                            AppendLogToFile($"[ADMS-BIOPHOTO] Nhan anh JPG tu {SN} -> da tu dong day sang may cu .219 (2145251301666): {bioBody.Substring(0, Math.Min(90, bioBody.Length))}...");
                        }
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

                            // Không broadcast từ máy đời cũ MB80SL (2145251301666) sang các máy SenseFace 7A
                            if (!SN.Equals("2145251301666", StringComparison.OrdinalIgnoreCase))
                            {
                                string cmd = $"C:{_queueService.NextCommandId()}:DATA UPDATE {payload}";
                                _queueService.BroadcastCommand(cmd, excludeSn: SN);
                                AppendLogToFile($"  [ADMS-SYNC] Da day lenh: {cmd.Substring(0, Math.Min(100, cmd.Length))}...");
                            }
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

                                    // 1. Lưu vĩnh viễn vào MySQL Database (chạy ngầm để không block máy chấm công)
                                    string currentDeviceIp = ip;
                                    _ = Task.Run(async () =>
                                    {
                                        try
                                        {
                                            using var scope = _scopeFactory.CreateScope();
                                            var db = scope.ServiceProvider.GetRequiredService<ZKFaceAPI.Data.AppDbContext>();
                                            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlInterpolatedAsync(
                                                db.Database,
                                                $"INSERT IGNORE INTO attendance_records (pin, timestamp, in_out_mode, verify_mode, device_ip) VALUES ({pin}, {timestamp}, {inOutMode}, {verifyMode}, {currentDeviceIp});"
                                            );
                                        }
                                        catch (Exception dbEx)
                                        {
                                            AppendLogToFile($"  [MYSQL-ATTLOG-ERROR] PIN={pin}: {dbEx.Message}");
                                        }
                                    });

                                    // 2. Bắn Notification cho lượt điểm danh mới và đẩy sang EMS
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
    /// Bước 2.5: Máy chấm công trả kết quả sau khi nhận lệnh DATA QUERY (BIODATA / biophoto)
    /// </summary>
    [HttpPost("/iclock/querydata")]
    public async Task<IActionResult> QueryData([FromQuery] string? SN, [FromQuery] string? type, [FromQuery] string? tablename, [FromQuery] string? cmdid)
    {
        string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        if (!string.IsNullOrEmpty(SN))
        {
            _queueService.RegisterDevice(SN, ip);
        }

        using (StreamReader reader = new StreamReader(Request.Body))
        {
            string body = await reader.ReadToEndAsync();
            string effectiveTable = !string.IsNullOrEmpty(tablename) ? tablename : (type ?? "");
            AppendLogToFile($"[ADMS-QUERYDATA] SN={SN} IP={ip} type={type} tablename={tablename} cmdid={cmdid} bodyLen={body.Length}");

            if (!string.IsNullOrEmpty(SN) && !string.IsNullOrWhiteSpace(body))
            {
                var knownSns = GetKnownDeviceSns().ToList();
                var lines = body.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int bioCount = 0;
                int queuedTotal = 0;

                foreach (var rawLine in lines)
                {
                    string trimmed = rawLine.Trim();
                    if (string.IsNullOrEmpty(trimmed)) continue;

                    bool looksLikeBio = effectiveTable.IndexOf("biodata", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        trimmed.StartsWith("BIODATA ", StringComparison.OrdinalIgnoreCase) ||
                                        trimmed.StartsWith("BIODATA\t", StringComparison.OrdinalIgnoreCase) ||
                                        (trimmed.IndexOf("Pin=", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                         trimmed.IndexOf("Tmp=", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (looksLikeBio && trimmed.IndexOf("Tmp=", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string payload = trimmed;
                        if (!payload.StartsWith("BIODATA", StringComparison.OrdinalIgnoreCase))
                        {
                            int idx = payload.IndexOf("BIODATA ", StringComparison.OrdinalIgnoreCase);
                            if (idx < 0) idx = payload.IndexOf("BIODATA\t", StringComparison.OrdinalIgnoreCase);
                            payload = idx > 0 ? payload.Substring(idx) : "BIODATA " + payload;
                        }

                        queuedTotal += _queueService.CacheAndBroadcastBiodata(SN, payload, knownSns);
                        bioCount++;
                    }
                    else if ((effectiveTable.IndexOf("biophoto", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              trimmed.IndexOf("Content=", StringComparison.OrdinalIgnoreCase) >= 0) &&
                             trimmed.IndexOf("PIN=", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             trimmed.IndexOf("Content=", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string bioBody = trimmed;
                        if (bioBody.StartsWith("biophoto ", StringComparison.OrdinalIgnoreCase) ||
                            bioBody.StartsWith("biophoto\t", StringComparison.OrdinalIgnoreCase))
                        {
                            bioBody = bioBody.Substring(9).TrimStart();
                        }
                        string cmd = $"C:{_queueService.NextCommandId()}:DATA UPDATE biophoto {bioBody}";
                        _queueService.EnqueueCommand("2145251301666", cmd);
                        AppendLogToFile($"[ADMS-BIOPHOTO] Nhan anh JPG tu {SN} -> da day sang may cu 2145251301666: {bioBody.Substring(0, Math.Min(100, bioBody.Length))}...");
                        bioCount++;
                    }
                }

                if (bioCount > 0)
                {
                    AppendLogToFile($"[ADMS-QUERYDATA] Da thu {bioCount} khuon mat tu {SN} -> Tong cache={_queueService.CachedBiodataCount}, da xep hang {queuedTotal} lenh sang may khac.");
                }
            }
        }

        return Content("OK", "text/plain");
    }

    /// <summary>
    /// Bước 3: Máy chấm công "hỏi thăm" xem server có lệnh gì cần thực thi không
    /// Trả về tối đa 10 lệnh (giới hạn 60KB) mỗi lượt để đồng bộ nhanh qua LAN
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

        // Trả về 1 lệnh mỗi lượt để đảm bảo máy SenseFace 7A thực thi trọn vẹn 100%, không bị rơi lệnh khi gộp lô
        var cmd = _queueService.DequeueCommand(SN);
        if (!string.IsNullOrEmpty(cmd))
        {
            string preview = cmd.Substring(0, Math.Min(120, cmd.Length));
            AppendLogToFile($"[ADMS-CMD] Day 1 lenh xuong may {SN}: {preview}...");
            return Content(cmd + "\n", "text/plain");
        }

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
            if (!body.Contains("Return=0") || body.Contains("CMD=DATA QUERY"))
            {
                AppendLogToFile($"[ADMS-RES] Ket qua lenh tu may {SN}: {body}");
            }
        }
        return Content("OK", "text/plain");
    }
}
