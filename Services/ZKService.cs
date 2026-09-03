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
        lock (_lock)
        {
            // Disconnect old
            foreach (var conn in _connections)
            {
                conn.Disconnect();
            }
            _connections.Clear();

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
                    _connections.Add(conn);
                    _logger.LogInformation($"[ZKService] Connected to device {config.IP}");
                }
                else
                {
                    lastError = res.Message;
                    _logger.LogWarning($"[ZKService] Failed to connect to {config.IP}: {res.Message}");
                }
            }

            return new ConnectResult 
            { 
                Success = successCount > 0, 
                Message = successCount > 0 ? $"Đã kết nối {successCount}/{configs.Count} thiết bị." : $"Lỗi kết nối. Lỗi cuối: {lastError}",
                ErrorCode = successCount > 0 ? 0 : -1
            };
        }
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
        lock (_lock)
        {
            var first = _connections.FirstOrDefault(c => c.IsConnected);
            if (first != null) return first.GetDeviceInfo();
            return new DeviceInfo();
        }
    }

    public List<ZKConnection> GetAllConnections()
    {
        lock (_lock)
        {
            return _connections.Where(c => c.IsConnected).ToList();
        }
    }

    public List<object> GetAllDevicesStatus()
    {
        lock (_lock)
        {
            return _connections.Select(c => new 
            { 
                ip = c.DeviceIP, 
                connected = c.IsConnected, 
                info = c.IsConnected ? c.GetDeviceInfo(false) : null 
            }).Cast<object>().ToList();
        }
    }

    public List<UserRecord> GetAllUsers()
    {
        var dict = new Dictionary<string, UserRecord>();
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                var users = conn.GetAllUsers();
                foreach (var u in users) dict[u.Pin] = u;
            }
        }
        return dict.Values.ToList();
    }
    
    public void LoadAllFacesToMemory()
    {
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                conn.LoadAllFacesToMemory();
            }
        }
    }

    public bool CheckUserFace(string pin)
    {
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.CheckUserFace(pin)) return true;
            }
        }
        return false;
    }

    public List<AttendanceLog> GetAttendanceLogs()
    {
        var allLogs = new List<AttendanceLog>();
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                var logs = conn.GetAttendanceLogs();
                if (logs != null)
                {
                    allLogs.AddRange(logs);
                }
            }
        }
        // Xóa trùng lặp nếu user quẹt liên tục trên 2 máy cùng 1 giây (hiếm gặp nhưng an toàn)
        return allLogs.GroupBy(l => new { l.Pin, l.Timestamp }).Select(g => g.First()).OrderBy(l => l.Timestamp).ToList();
    }

    public bool ClearAttendanceLogs()
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.ClearAttendanceLogs()) success = true;
            }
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
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                var res = conn.SetUserWithResult(pin, name, password, privilege, enabled, cardNumber);
                if (res.Success) anySuccess = true;
                msgs += $"[{conn.DeviceIP}: {res.SdkMessage}] ";
            }
        }
        return (anySuccess, 0, msgs);
    }

    public List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)> SetUsersBatchWithResult(List<(string Pin, string Name, string Password, int Privilege, bool Enabled, string CardNumber, string? FacePhoto)> users)
    {
        var finalResult = new List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)>();
        
        lock (_lock)
        {
            var connectedDevices = _connections.Where(c => c.IsConnected).ToList();
            if (!connectedDevices.Any()) return finalResult;

            // Đẩy xuống máy đầu tiên để làm kết quả chính thức cho hàm trả về (hoặc có thể gom lại)
            var res = connectedDevices[0].SetUsersBatchWithResult(users);
            finalResult.AddRange(res);

            // Đẩy thầm lặng xuống các máy còn lại
            for (int i = 1; i < connectedDevices.Count; i++)
            {
                connectedDevices[i].SetUsersBatchWithResult(users);
            }
        }
        return finalResult;
    }

    public bool DeleteUser(string pin)
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.DeleteUser(pin)) success = true;
            }
        }
        return success;
    }

    public bool ClearAllUsers()
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.ClearAllUsers()) success = true;
            }
        }
        return success;
    }

    public FaceUploadResult UploadFace(string pin, string faceDataBase64)
    {
        FaceUploadResult? lastRes = null;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                lastRes = conn.UploadFace(pin, faceDataBase64);
            }
        }
        return lastRes ?? new FaceUploadResult { Success = false, Message = "No devices connected" };
    }

    public FaceDownloadResult DownloadFace(string pin)
    {
        lock (_lock)
        {
            // Thử tải từ máy đầu tiên có mặt
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                var res = conn.DownloadFace(pin);
                if (res.Success) return res;
            }
        }
        return new FaceDownloadResult { Success = false };
    }

    public bool DeleteFace(string pin)
    {
        bool success = false;
        lock (_lock)
        {
            foreach (var conn in _connections.Where(c => c.IsConnected))
            {
                if (conn.DeleteFace(pin)) success = true;
            }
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
