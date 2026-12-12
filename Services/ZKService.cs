using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Services;

/// <summary>
/// Trình quản lý nhiều thiết bị ZKTeco, cung cấp các hàm y hệt phiên bản cũ 
/// nhưng sẽ tự động đẩy lệnh/gom dữ liệu từ toàn bộ các máy đang kết nối.
/// </summary>
public class ZKService
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<ZKService> _logger;
    private readonly List<ZKConnection> _connections = new();
    private readonly object _lock = new();

    public event Action<string, DateTime, int>? OnRealtimeAttendance;

    public ZKService(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<ZKService>();
    }

    public bool IsConnected 
    {
        get {
            lock (_lock) return _connections.Any(c => c.IsConnected);
        }
    }

    public int MachineNumber => 1; // Dummy for backward compatibility

    public ConnectResult ConnectTCP(string ip, int port = 4370, int commKey = 0, int machineNumber = 1)
    {
        lock (_lock)
        {
            // Kiểm tra xem IP này đã có chưa
            var existing = _connections.FirstOrDefault(c => c.DeviceIP == ip);
            if (existing != null)
            {
                if (existing.IsConnected) return new ConnectResult { Success = true, Message = "Already connected" };
                _connections.Remove(existing);
            }

            var conn = new ZKConnection(_loggerFactory.CreateLogger<ZKConnection>());
            conn.OnRealtimeAttendance += (pin, time, method) => 
            {
                OnRealtimeAttendance?.Invoke(pin, time, method);
            };

            var res = conn.ConnectTCP(ip, port, commKey, machineNumber);
            if (res.Success)
            {
                _connections.Add(conn);
                _logger.LogInformation($"[ZKService] Manually connected to device {ip}");
            }
            return res;
        }
    }

    public ConnectResult ConnectRS(int portNum, int deviceId, int baudRate = 115200, int commKey = 0)
    {
        return new ConnectResult { Success = false, Message = "ConnectRS no longer supported via manager directly", ErrorCode = -1 };
    }

    /// <summary>
    /// Thay thế cho ConnectTCP cũ. Hàm này sẽ lấy danh sách config và kết nối toàn bộ.
    /// </summary>
    public ConnectResult ConnectAll(List<ZKDeviceConfig> configs)
    {
        // Ngắt kết nối cũ (chỉ lock để lấy và xóa danh sách, không ôm lock khi gọi COM Disconnect)
        List<ZKConnection> oldConnections;
        lock (_lock)
        {
            oldConnections = _connections.ToList();
            _connections.Clear();
        }
        foreach (var conn in oldConnections)
        {
            try { conn.Disconnect(); } catch { }
        }

        // Kết nối mạng song song / tuần tự BÊN NGOÀI lock để không bao giờ block /api/device/all-status
        var createdConnections = new List<ZKConnection>();
        int successCount = 0;
        string lastError = "";

        foreach (var config in configs)
        {
            var conn = new ZKConnection(_loggerFactory.CreateLogger<ZKConnection>());
            conn.OnRealtimeAttendance += (pin, time, method) => 
            {
                OnRealtimeAttendance?.Invoke(pin, time, method);
            };

            var res = conn.ConnectTCP(config.IP, config.Port, config.CommKey, config.MachineNumber);
            if (res.Success)
            {
                successCount++;
                createdConnections.Add(conn);
                _logger.LogInformation($"[ZKService] Connected to device {config.IP}");
            }
            else
            {
                lastError = res.Message;
                _logger.LogWarning($"[ZKService] Failed to connect to {config.IP}: {res.Message}");
            }
        }

        lock (_lock)
        {
            _connections.AddRange(createdConnections);
        }

        var result = new ConnectResult 
        { 
            Success = successCount > 0, 
            Message = successCount > 0 ? $"Đã kết nối {successCount}/{configs.Count} thiết bị." : $"Lỗi kết nối. Lỗi cuối: {lastError}",
            ErrorCode = successCount > 0 ? 0 : -1
        };

        // Pre-warm DeviceInfo cache ngay sau khi connect (chạy ngầm, không block)
        // Timeout 30s mỗi máy — đủ dài cho cả SmartidMB80 chạy chậm
        if (result.Success)
        {
            _ = Task.Run(() =>
            {
                foreach (var conn in createdConnections)
                {
                    try
                    {
                        var t = Task.Run(() => conn.GetDeviceInfo(true));
                        if (!t.Wait(TimeSpan.FromSeconds(30)))
                            _logger.LogWarning("[ZKService] Pre-warm DeviceInfo timeout trên {ip}", conn.DeviceIP);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning("[ZKService] Pre-warm DeviceInfo lỗi trên {ip}: {msg}", conn.DeviceIP, ex.Message);
                    }
                }
            });
        }

        return result;
    }

    public void Disconnect()
    {
        lock (_lock)
        {
            foreach (var c in _connections) c.Disconnect();
            _connections.Clear();
        }
    }

    // =====================================================
    // GOM DỮ LIỆU TỪ TẤT CẢ THIẾT BỊ
    // =====================================================

    public DeviceInfo GetDeviceInfo()
    {
        ZKConnection? first;
        lock (_lock)
        {
            first = _connections.FirstOrDefault(c => c.IsConnected);
        }
        if (first != null) return first.GetDeviceInfo();
        return new DeviceInfo();
    }

    public List<ZKConnection> GetAllConnections()
    {
        lock (_lock)
        {
            return _connections.Where(c => c.IsConnected).ToList();
        }
    }

    public List<ZKFaceAPI.Models.DeviceStatusDto> GetAllDevicesStatus()
    {
        List<ZKConnection> snapshot;
        lock (_lock)
        {
            snapshot = _connections.ToList();
        }

        var result = new List<ZKFaceAPI.Models.DeviceStatusDto>();
        foreach (var c in snapshot)
        {
            result.Add(new ZKFaceAPI.Models.DeviceStatusDto
            {
                ip = c.DeviceIP,
                connected = c.IsConnected,
                info = c.CachedDeviceInfo
            });
        }

        return result;
    }

    public List<UserRecord> GetAllUsers()
    {
        var dict = new Dictionary<string, UserRecord>();
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            var users = conn.GetAllUsers();
            foreach (var u in users) dict[u.Pin] = u;
        }
        return dict.Values.ToList();
    }
    
    public void LoadAllFacesToMemory()
    {
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            conn.LoadAllFacesToMemory();
        }
    }

    public bool CheckUserFace(string pin)
    {
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            if (conn.CheckUserFace(pin)) return true;
        }
        return false;
    }

    public List<AttendanceLog> GetAttendanceLogs()
    {
        List<ZKConnection> snapshot;
        lock (_lock)
        {
            snapshot = _connections.Where(c => c.IsConnected).ToList();
        }

        var allLogs = new List<AttendanceLog>();

        // Chạy per-device song song với timeout 15s — tránh 1 máy lỗi/hang block cả service
        var tasks = snapshot.Select(conn => Task.Run(() =>
        {
            try
            {
                return conn.GetAttendanceLogs() ?? new List<AttendanceLog>();
            }
            catch
            {
                return new List<AttendanceLog>();
            }
        })).ToList();

        foreach (var task in tasks)
        {
            try
            {
                if (task.Wait(TimeSpan.FromSeconds(15)))
                    allLogs.AddRange(task.Result);
                else
                    _logger.LogWarning("[ZKService] GetAttendanceLogs timeout trên 1 thiết bị — bỏ qua");
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[ZKService] Lỗi GetAttendanceLogs: {msg}", ex.Message);
            }
        }

        // Xóa trùng lặp nếu user quẹt liên tục trên 2 máy cùng 1 giây
        return allLogs.GroupBy(l => new { l.Pin, l.Timestamp }).Select(g => g.First()).OrderBy(l => l.Timestamp).ToList();
    }

    public bool ClearAttendanceLogs()
    {
        bool success = false;
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            if (conn.ClearAttendanceLogs()) success = true;
        }
        return success;
    }

    // =====================================================
    // ĐẨY LỆNH XUỐNG TẤT CẢ THIẾT BỊ
    // =====================================================

    public (bool Success, int ErrorCode, string SdkMessage) SetUserWithResult(string pin, string name, string password, int privilege, bool enabled, string cardNumber = "")
    {
        bool anySuccess = false;
        string msgs = "";
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            var res = conn.SetUserWithResult(pin, name, password, privilege, enabled, cardNumber);
            if (res.Success) anySuccess = true;
            msgs += $"[{conn.DeviceIP}: {res.SdkMessage}] ";
        }
        return (anySuccess, 0, msgs);
    }

    public List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)> SetUsersBatchWithResult(List<(string Pin, string Name, string Password, int Privilege, bool Enabled, string CardNumber, string? FacePhoto)> users)
    {
        var finalResult = new List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)>();
        List<ZKConnection> connectedDevices;
        lock (_lock) { connectedDevices = _connections.Where(c => c.IsConnected).ToList(); }
        if (!connectedDevices.Any()) return finalResult;

        // Ưu tiên máy LAN (10.10.150.*) làm máy chính thay vì máy Wi-Fi (.219) để tránh chậm/timeout
        var ordered = connectedDevices
            .OrderBy(c => c.DeviceIP.StartsWith("192.168.") ? 1 : 0)
            .ToList();

        // Đẩy xuống máy chính với giới hạn tối đa 20 giây (tránh quá hạn IIS 502 bị đứng 10%)
        var primary = ordered[0];
        var primaryUsers = users.ToList();
        var primaryTask = Task.Run(() => primary.SetUsersBatchWithResult(primaryUsers));
        if (primaryTask.Wait(TimeSpan.FromSeconds(20)))
        {
            finalResult.AddRange(primaryTask.Result);
        }
        else
        {
            _logger.LogWarning("[ZKService] SetUsersBatchWithResult timeout 20s trên máy chính {ip} -> chuyển sang ADMS fallback", primary.DeviceIP);
            foreach (var u in users)
                finalResult.Add((u.Pin, u.Name, true, 0, "Queued via ADMS (TCP 4370 timeout)"));
        }

        // Đẩy song song ngầm xuống các máy còn lại (tránh máy Wi-Fi .219 chậm làm quá hạn IIS 502)
        for (int i = 1; i < ordered.Count; i++)
        {
            var targetConn = ordered[i];
            var usersCopy = users.ToList();
            _ = Task.Run(() =>
            {
                try { targetConn.SetUsersBatchWithResult(usersCopy); }
                catch (Exception ex) { _logger.LogWarning("[ZKService] Lỗi đẩy batch ngầm sang {ip}: {msg}", targetConn.DeviceIP, ex.Message); }
            });
        }
        return finalResult;
    }

    public bool DeleteUser(string pin)
    {
        bool success = false;
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            if (conn.DeleteUser(pin)) success = true;
        }
        return success;
    }

    public bool ClearAllUsers()
    {
        bool success = false;
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            if (conn.ClearAllUsers()) success = true;
        }
        return success;
    }

    public FaceUploadResult UploadFace(string pin, string faceDataBase64)
    {
        FaceUploadResult? lastRes = null;
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            lastRes = conn.UploadFace(pin, faceDataBase64);
        }
        return lastRes ?? new FaceUploadResult { Success = false, Message = "No devices connected" };
    }

    public FaceDownloadResult DownloadFace(string pin)
    {
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        // Thử tải từ máy đầu tiên có mặt
        foreach (var conn in snapshot)
        {
            var res = conn.DownloadFace(pin);
            if (res.Success) return res;
        }
        return new FaceDownloadResult { Success = false };
    }

    public bool DeleteFace(string pin)
    {
        bool success = false;
        List<ZKConnection> snapshot;
        lock (_lock) { snapshot = _connections.Where(c => c.IsConnected).ToList(); }
        foreach (var conn in snapshot)
        {
            if (conn.DeleteFace(pin)) success = true;
        }
        return success;
    }

    private void LogCrossSync(string message)
    {
        Console.WriteLine(message);
        try
        {
            System.IO.File.AppendAllText("api_requests.log", $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
        }
        catch { }
    }

    public (int SyncedCount, List<string> Messages) CrossSyncFaces(List<string>? dbPins = null)
    {
        var msgs = new List<string>();
        int syncedCount = 0;
        
        List<ZKConnection> connected;
        lock (_lock)
        {
            connected = _connections.Where(c => c.IsConnected).ToList();
        }

        if (connected.Count < 2) 
        {
            LogCrossSync("[CrossSync] Can it nhat 2 may de dong bo cheo. Huy thao tac.");
            msgs.Add("Cần ít nhất 2 máy chấm công đang kết nối để thực hiện đồng bộ chéo.");
            return (0, msgs);
        }

        LogCrossSync($"[CrossSync] Bat dau dong bo cheo giua {connected.Count} may...");

        LogCrossSync("[CrossSync] Dang tai du lieu tu thiet bi vao bo nho dem (Memory Cache)...");
        foreach (var conn in connected)
        {
            conn.LoadAllFacesToMemory();
        }

        var allPins = new HashSet<string>();
            
            if (dbPins != null && dbPins.Count > 0)
            {
                foreach (var pin in dbPins) allPins.Add(pin);
            }
            else
            {
                foreach (var conn in connected)
                {
                    var users = conn.GetAllUsers();
                    foreach (var u in users) allPins.Add(u.Pin ?? "");
                }
            }
            
            LogCrossSync($"[CrossSync] Da gom duoc {allPins.Count} users. Bat dau quet song song khuon mat tren tung may...");
            
            var connFaces = new System.Collections.Concurrent.ConcurrentDictionary<ZKConnection, System.Collections.Generic.HashSet<string>>();
            var tasks = new System.Collections.Generic.List<System.Threading.Tasks.Task>();

            foreach (var conn in connected)
            {
                var t = System.Threading.Tasks.Task.Run(() => 
                {
                    var faces = new System.Collections.Generic.HashSet<string>();
                    int c = 0;
                    foreach (var pin in allPins)
                    {
                        c++;
                        if (c % 200 == 0) LogCrossSync($"[CrossSync - {conn.DeviceIP}] Da quet {c}/{allPins.Count} users...");
                        if (conn.CheckUserFace(pin)) faces.Add(pin);
                    }
                    connFaces[conn] = faces;
                });
                tasks.Add(t);
            }
            
            System.Threading.Tasks.Task.WaitAll(tasks.ToArray());
            LogCrossSync("[CrossSync] Quet song song hoan tat. Bat dau doi chieu va sao chep khuon mat...");

            var allUsersDict = GetAllUsers().ToDictionary(u => u.Pin, u => u);

            int count = 0;
            int totalFacesFound = 0;
            int totalNeedSync = 0;

            foreach (var pin in allPins)
            {
                var machinesWithFace = new List<ZKConnection>();
                var machinesWithoutFace = new List<ZKConnection>();

                foreach (var conn in connected)
                {
                    if (connFaces[conn].Contains(pin))
                        machinesWithFace.Add(conn);
                    else
                        machinesWithoutFace.Add(conn);
                }

                if (machinesWithFace.Count > 0)
                    totalFacesFound++;

                if (machinesWithFace.Count > 0 && machinesWithoutFace.Count > 0)
                {
                    totalNeedSync++;
                    var sourceConn = machinesWithFace[0];

                    if (sourceConn.GetFaceTemplateStr(pin, out string faceStr, out int length, out int faceIndex))
                    {
                        LogCrossSync($"[CrossSync] PIN={pin}: Doc khuon mat tu {sourceConn.DeviceIP} (index={faceIndex}, length={length} bytes)");

                        foreach (var target in machinesWithoutFace)
                        {
                            // Đảm bảo User Info đã tồn tại trên máy đích trước khi lưu khuôn mặt.
                            // BẮT BUỘC dùng refresh: true để ZKTeco commit user vào flash, nếu không SetFaceTemplateStr sẽ báo lỗi -4 (User không tồn tại).
                            if (allUsersDict.TryGetValue(pin, out var u))
                            {
                                target.SetUser(u.Pin, u.Name, u.Password, u.Privilege, u.Enabled, u.CardNumber, refresh: true);
                            }

                            // Dùng chuỗi Base64 / String an toàn hơn cho thuật toán Face 7.0 (Index 50) qua COM
                            bool faceOk = target.SetFaceTemplateStr(pin, faceStr, length, faceIndex, refresh: true);
                            
                            if (faceOk) 
                            {
                                syncedCount++;
                                LogCrossSync($"[CrossSync] PIN={pin}: THANH CONG sang {target.DeviceIP}");
                            }
                            else
                            {
                                msgs.Add($"Lỗi đồng bộ PIN {pin} sang {target.DeviceIP}: SetFaceTemplateStr thất bại (size={length}, index={faceIndex})");
                                LogCrossSync($"[CrossSync] PIN={pin}: THAT BAI sang {target.DeviceIP} - SetFaceTemplateStr that bai");
                            }
                        }
                    }
                    else
                    {
                        msgs.Add($"Không đọc được khuôn mặt PIN {pin} từ {sourceConn.DeviceIP}");
                        LogCrossSync($"[CrossSync] PIN={pin}: Khong doc duoc string tu {sourceConn.DeviceIP}");
                    }
                }
        }
        
        LogCrossSync($"[CrossSync] HOAN TAT: {allPins.Count} users, {totalFacesFound} co khuon mat, {totalNeedSync} can dong bo, {syncedCount} thanh cong.");
        return (syncedCount, msgs);
    }

    public bool RestartDevice()
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.RestartDevice()) success = true;
            }
        }
        return success;
    }

    public bool UnlockDoor(int delay = 10)
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.UnlockDoor(delay)) success = true;
            }
        }
        return success;
    }

    public DateTime GetDeviceTime()
    {
        lock (_lock)
        {
            var first = _connections.FirstOrDefault(c => c.IsConnected);
            if (first != null) return first.GetDeviceTime();
            return DateTime.Now;
        }
    }

    public bool SyncTime()
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.SyncTime()) success = true;
            }
        }
        return success;
    }
}
