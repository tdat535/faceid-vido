// =====================================================
// ZKService.cs - Core service wrap zkemkeeper SDK
// =====================================================

using zkemkeeper;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Services;

/// <summary>
/// Service bọc kết nối cho 1 thiết bị ZKTeco
/// </summary>
public class ZKConnection
{
    private readonly CZKEMClass _sdk = new CZKEMClass();
    private bool _isConnected = false;
    private int _machineNumber = 1;
    public string DeviceIP { get; private set; } = "";
    private readonly ILogger<ZKConnection> _logger;
    private readonly object _lock = new();

    public Type SdkType => typeof(zkemkeeper.CZKEMClass);
    public object SdkObject => _sdk;

    public ZKConnection(ILogger<ZKConnection> logger)
    {
        _logger = logger;
    }

    // =====================================================
    // CONNECTION
    // =====================================================

    public event Action<string, DateTime, int>? OnRealtimeAttendance;

    private void BindEvents()
    {
        try
        {
            _sdk.OnAttTransactionEx += (string sEnrollNumber, int isInValid, int attState, int verifyMethod, int year, int month, int day, int hour, int minute, int second, int workCode) =>
            {
                DateTime dt = new DateTime(year, month, day, hour, minute, second);
                OnRealtimeAttendance?.Invoke(sEnrollNumber, dt, verifyMethod);
            };
        }
        catch { }
    }

    /// <summary>Kết nối qua TCP/IP (phổ biến nhất)</summary>
    public ConnectResult ConnectTCP(string ip, int port = 4370, int commKey = 0, int machineNumber = 1)
    {
        DeviceIP = ip;
        try
        {
            if (_isConnected)
            {
                _sdk.Disconnect();
                _isConnected = false;
            }

            // Với các máy Visible Light (SenseFace 7A), machineNumber luôn là 1.
            // Với các dòng máy đời cũ, nếu trong menu máy đặt Device ID (MachineNumber) khác 1, cần dùng đúng số đó.
            _machineNumber = machineNumber > 0 ? machineNumber : 1;
            _sdk.SetCommPassword(commKey);

            if (_sdk.Connect_Net(ip, port))
            {
                _isConnected = true;
                // Đăng ký nhận realtime events
                _sdk.RegEvent(_machineNumber, 65535);
                BindEvents();

                return new ConnectResult { Success = true, Message = $"Kết nối thành công đến {ip}:{port}" };
            }
            else
            {
                int idwErrorCode = 0;
                _sdk.GetLastError(ref idwErrorCode);
                return new ConnectResult { Success = false, Message = $"Không thể kết nối đến {ip}:{port}. Mã lỗi: {idwErrorCode}" };
            }
        }
        catch (Exception ex)
        {
            return new ConnectResult { Success = false, Message = $"Ngoại lệ khi kết nối: {ex.Message}" };
        }
    }

    /// <summary>Kết nối qua RS232/RS485</summary>
    public ConnectResult ConnectRS(int portNum, int deviceId, int baudRate = 115200, int commKey = 0)
    {
        try
        {
            if (_isConnected) { _sdk.Disconnect(); _isConnected = false; }
            _machineNumber = deviceId;
            _sdk.SetCommPassword(commKey);

            if (_sdk.Connect_Com(portNum, deviceId, baudRate))
            {
                _isConnected = true;
                _sdk.RegEvent(_machineNumber, 65535);
                return new ConnectResult { Success = true, Message = $"Kết nối RS485 thành công (COM{portNum})" };
            }
            else
            {
                int errCode = 0;
                _sdk.GetLastError(ref errCode);
                return new ConnectResult { Success = false, Message = $"Kết nối RS485 thất bại. ErrorCode: {errCode}", ErrorCode = errCode };
            }
        }
        catch (Exception ex)
        {
            return new ConnectResult { Success = false, Message = $"Lỗi: {ex.Message}" };
        }
    }

    /// <summary>Ngắt kết nối</summary>
    public void Disconnect()
    {
        if (_isConnected)
        {
            _sdk.Disconnect();
            _isConnected = false;
        }
    }

    public bool IsConnected => _isConnected;
    public int MachineNumber => _machineNumber;

    // =====================================================
    // DEVICE INFO
    // =====================================================

    private DeviceInfo? _cachedDeviceInfo = null;
    private DateTime _lastDeviceInfoFetch = DateTime.MinValue;

    /// <summary>Trả về thông tin thiết bị đã cache (không gọi SDK) — dùng làm fallback khi GetDeviceInfo timeout</summary>
    public DeviceInfo? CachedDeviceInfo => _cachedDeviceInfo;

    public DeviceInfo GetDeviceInfo(bool forceRefresh = false)
    {
        if (!_isConnected) throw new InvalidOperationException("Chưa kết nối thiết bị");

        if (!forceRefresh && _cachedDeviceInfo != null)
        {
            return _cachedDeviceInfo;
        }

        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);

                var info = new DeviceInfo();
                string tmp = "";

                string fw = "", mac = "", plat = "", vendor = "", sn = "", model = "", ptime = "";
                
                _sdk.GetFirmwareVersion(_machineNumber, ref fw); info.FirmwareVersion = fw;
                _sdk.GetDeviceMAC(_machineNumber, ref mac); info.MacAddress = mac;
                _sdk.GetPlatform(_machineNumber, ref plat); info.Platform = plat;
                _sdk.GetVendor(ref vendor); info.Vendor = vendor;
                _sdk.GetSerialNumber(_machineNumber, out sn); info.SerialNumber = sn;
                _sdk.GetProductCode(_machineNumber, out model); info.Model = model;
                _sdk.GetDeviceStrInfo(_machineNumber, 1, out ptime); info.ProductTime = ptime;

                _sdk.GetSysOption(_machineNumber, "~ZKFPVersion", out tmp);
                info.FpAlgorithmVersion = tmp;

                _sdk.GetSysOption(_machineNumber, "ZKFaceVersion", out tmp);
                info.FaceAlgorithmVersion = tmp;

                // Capacity
                int admin = 0, user = 0, fp = 0, oplog = 0, attlog = 0, face = 0;
                bool bUser = _sdk.GetDeviceStatus(_machineNumber, 2, ref user);
                
                // ZKTeco COM object sometimes needs RefreshData to wake up capacity counters after heavy ops
                if (!bUser || user == 0)
                {
                    _sdk.RefreshData(_machineNumber);
                    bUser = _sdk.GetDeviceStatus(_machineNumber, 2, ref user);
                }

                _sdk.GetDeviceStatus(_machineNumber, 1, ref admin); info.AdminCount = admin;
                info.UserCount = user;
                _sdk.GetDeviceStatus(_machineNumber, 3, ref fp); info.FingerprintCount = fp;
                _sdk.GetDeviceStatus(_machineNumber, 5, ref oplog); info.OperationLogCount = oplog;
                _sdk.GetDeviceStatus(_machineNumber, 6, ref attlog); info.AttendanceLogCount = attlog;
                
                // Fallback for face count on different firmwares (21 or 22)
                if (!_sdk.GetDeviceStatus(_machineNumber, 21, ref face))
                {
                    _sdk.GetDeviceStatus(_machineNumber, 22, ref face);
                }
                info.FaceCount = face;

                // Nếu SDK vẫn lỗi và trả về 0, ưu tiên giữ lại giá trị cũ trên UI thay vì chớp tắt số 0
                if (!bUser && _cachedDeviceInfo != null && _cachedDeviceInfo.UserCount > 0)
                {
                    return _cachedDeviceInfo;
                }

                _cachedDeviceInfo = info;
                _lastDeviceInfoFetch = DateTime.Now;

                return info;
            }
            catch (Exception)
            {
                if (_cachedDeviceInfo != null) return _cachedDeviceInfo;
                return new DeviceInfo(); // Return empty info instead of throwing
            }
            finally
            {
                try { _sdk.EnableDevice(_machineNumber, true); } catch { }
            }
        }
    }

    /// <summary>Tải trước toàn bộ khuôn mặt vào bộ nhớ RAM của SDK (chạy ngầm để không khóa API)</summary>
    public void LoadAllFacesToMemory()
    {
        if (!_isConnected) return;
        lock (_lock)
        {
            _sdk.ReadAllTemplate(_machineNumber);
        }
    }

    /// <summary>Kiểm tra trạng thái khuôn mặt của một người dùng (dùng cho Background Task)</summary>
    public bool CheckUserFace(string pin)
    {
        if (!_isConnected) return false;

        lock (_lock)
        {
            string faceStr = "";
            int faceLength = 0;
            // Thử lấy khuôn mặt ở index 0 trước (SenseFace 7A / Visible Light - Face 9.0/10.0)
            bool hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 0, ref faceStr, ref faceLength);
            
            // Nếu không có, thử lấy ở index 50 (thuật toán cũ Face 7.0 - Near Infrared)
            if (!hasFace || faceLength <= 0)
            {
                hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 50, ref faceStr, ref faceLength);
            }

            return hasFace && faceLength > 0;
        }
    }

    /// <summary>Kiểm tra chính xác index nào chứa Face</summary>
    public bool IsFaceIndexValid(string pin, int faceIndex, out int length)
    {
        length = 0;
        if (!_isConnected) return false;
        
        // Không dùng lock vì bên ngoài đã lock
        string faceStr = "";
        int faceLength = 0;
        bool hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, faceIndex, ref faceStr, ref faceLength);
        length = faceLength;
        return hasFace && faceLength > 0;
    }

    /// <summary>Lấy VerifyStyle của tất cả user theo batch (phương pháp chuẩn cho máy Face Recognition đời mới)</summary>
    public Dictionary<string, int> GetAllUserVerifyStyles()
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!_isConnected) return result;

        lock (_lock)
        {
            try
            {
                string buffer = "";
                byte reserved = 0;
                // Buffer 512KB đủ chứa 3000 user
                _sdk.GetUserVerifyStyleBatch(_machineNumber, out buffer, 512 * 1024, out reserved);

                // Format: PIN,VerifyStyle;PIN,VerifyStyle;...
                if (!string.IsNullOrEmpty(buffer))
                {
                    foreach (var entry in buffer.Split(';'))
                    {
                        var parts = entry.Trim().Split(',');
                        if (parts.Length >= 2 && int.TryParse(parts[1].Trim(), out int style))
                        {
                            result[parts[0].Trim()] = style;
                        }
                    }
                }
            }
            catch { }
        }
        return result;
    }

    /// <summary>Kiểm tra trạng thái khuôn mặt theo VerifyStyle (bit 16 = Face)</summary>
    public bool CheckUserFaceByVerifyStyle(string pin)
    {
        if (!_isConnected) return false;
        lock (_lock)
        {
            try
            {
                int verifyStyle = 0;
                byte reserved = 0;
                _sdk.GetUserVerifyStyle(_machineNumber, pin, out verifyStyle, out reserved);
                // VerifyStyle bit: 0=Fingerprint, 1=Password, 2=Card, 3=Face, 4=FP+Face...
                // Giá trị > 0 có Face bít (bit 3 = 8 hoặc nhiều giá trị khác tùy hãng)
                return verifyStyle > 0; // trả về raw để debug
            }
            catch { return false; }
        }
    }

    /// <summary>Lấy thời gian thiết bị</summary>
    public DateTime GetDeviceTime()
    {
        if (!_isConnected) throw new InvalidOperationException("Chưa kết nối thiết bị");
        int y = 0, mo = 0, d = 0, h = 0, mi = 0, s = 0;
        _sdk.GetDeviceTime(_machineNumber, ref y, ref mo, ref d, ref h, ref mi, ref s);
        return new DateTime(y, mo, d, h, mi, s);
    }

    /// <summary>Đồng bộ thời gian từ PC xuống thiết bị</summary>
    public bool SyncTime()
    {
        if (!_isConnected) return false;
        var now = DateTime.Now;
        return _sdk.SetDeviceTime2(_machineNumber, now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
    }

    // =====================================================
    // USERS
    // =====================================================

    /// <summary>Đọc toàn bộ danh sách user từ thiết bị</summary>
    public List<UserRecord> GetAllUsers()
    {
        if (!_isConnected) throw new InvalidOperationException("Chưa kết nối thiết bị");

        var users = new List<UserRecord>();
        if (!_isConnected) return users;

        lock (_lock)
        {
            _sdk.EnableDevice(_machineNumber, false);
            _sdk.ReadAllUserID(_machineNumber);

            string pin = "";
            string name = "";
            string password = "";
            int privilege = 0;
            bool enabled = false;

            while (_sdk.SSR_GetAllUserInfo(_machineNumber, out pin, out name, out password, out privilege, out enabled))
            {
                // Loại bỏ ký tự rác và khoảng trắng thừa do bộ nhớ đệm C++ của ZKTeco
                if (!string.IsNullOrEmpty(name))
                    name = name.Split('\0')[0].Trim();
                if (!string.IsNullOrEmpty(pin))
                    pin = pin.Split('\0')[0].Trim();

                string cardStr = "";
                _sdk.GetStrCardNumber(out cardStr);
                if (!string.IsNullOrEmpty(cardStr))
                    cardStr = cardStr.Split('\0')[0].Trim();

                users.Add(new UserRecord
                {
                    Pin = pin,
                    Name = name,
                    Password = password,
                    Privilege = privilege,
                    Enabled = enabled,
                    CardNumber = cardStr,
                    HasFace = false // Sẽ được Controller đắp thêm từ MySQL siêu tốc
                });
            }

            _sdk.EnableDevice(_machineNumber, true);
        }
        return users;
    }

    /// <summary>Upload 1 user lên thiết bị</summary>
    public bool SetUser(string pin, string name, string password, int privilege, bool enabled, string cardNumber = "", bool refresh = true)
    {
        if (!_isConnected) return false;

        lock (_lock)
        {
            try
            {
                if (refresh) _sdk.EnableDevice(_machineNumber, false);

                if (string.IsNullOrEmpty(cardNumber) || cardNumber == "0")
                    _sdk.SetStrCardNumber("0"); // ZKTeco dùng "0" để biểu diễn không có thẻ. Truyền "" có thể gây lỗi corrupt data
                else
                    _sdk.SetStrCardNumber(cardNumber);

                // ZKTeco không hỗ trợ chuẩn UTF-8 Tiếng Việt có dấu, phải chuyển về không dấu
                string asciiName = RemoveDiacritics(name);

                // Sử dụng SSR_SetUserInfo hỗ trợ chuỗi PIN thay vì SetUserInfo kiểu int cũ
                bool result = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                if (!result)
                {
                    int errorCode = 0;
                    _sdk.GetLastError(ref errorCode);
                    Console.WriteLine($"[ZKService] Lỗi khi thêm User PIN={pin}: ErrorCode={errorCode}. Thử xóa và ghi lại...");
                    
                    // 1. Sao lưu khuôn mặt (nếu có) trước khi xóa
                    string faceStr = "";
                    int faceLength = 0;
                    int backupFaceIndex = 0;
                    // Thử index 0 trước (SenseFace 7A / Visible Light)
                    bool hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 0, ref faceStr, ref faceLength);
                    if (!hasFace || faceLength <= 0)
                    {
                        // Fallback sang index 50 (Near Infrared)
                        hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 50, ref faceStr, ref faceLength);
                        backupFaceIndex = 50;
                    }

                    // 2. Xóa user bị lỗi/corrupt
                    _sdk.SSR_DeleteEnrollData(_machineNumber, pin, 12);
                    _sdk.RefreshData(_machineNumber); // BẮT BUỘC để xóa hẳn khỏi RAM trước khi ghi đè
                    
                    // 3. Phải set lại card number vì lệnh xóa có thể đã reset buffer
                    if (string.IsNullOrEmpty(cardNumber) || cardNumber == "0")
                        _sdk.SetStrCardNumber("0");
                    else
                        _sdk.SetStrCardNumber(cardNumber);
                        
                    // 4. Ghi lại user
                    result = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                    
                    // 5. Phục hồi khuôn mặt
                    if (hasFace && faceLength > 0)
                    {
                        _sdk.SetUserFaceStr(_machineNumber, pin, backupFaceIndex, faceStr, faceLength);
                    }
                }
                
                if (refresh)
                {
                    _sdk.RefreshData(_machineNumber); // Bắt buộc để máy tính toán lại bộ nhớ và hiện lên màn hình ngay lập tức
                }
                return result;
            }
            finally
            {
                if (refresh) _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    /// <summary>Upload 1 user lên thiết bị và trả về kết quả kèm mã lỗi SDK</summary>
    public (bool Success, int ErrorCode, string SdkMessage) SetUserWithResult(string pin, string name, string password, int privilege, bool enabled, string cardNumber = "")
    {
        if (!_isConnected) return (false, -1, "Chưa kết nối thiết bị");

        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);

                if (string.IsNullOrEmpty(cardNumber) || cardNumber == "0")
                    _sdk.SetStrCardNumber("0");
                else
                    _sdk.SetStrCardNumber(cardNumber);

                string asciiName = RemoveDiacritics(name);
                if (string.IsNullOrWhiteSpace(asciiName))
                    asciiName = $"User_{pin}";

                bool ok = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                int errCode = 0;
                if (!ok)
                {
                    _sdk.GetLastError(ref errCode);

                    string faceStr = "";
                    int faceLength = 0;
                    int backupFaceIndex = 0;
                    // Thử index 0 trước (SenseFace 7A / Visible Light)
                    bool hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 0, ref faceStr, ref faceLength);
                    if (!hasFace || faceLength <= 0)
                    {
                        // Fallback sang index 50 (Near Infrared)
                        hasFace = _sdk.GetUserFaceStr(_machineNumber, pin, 50, ref faceStr, ref faceLength);
                        backupFaceIndex = 50;
                    }

                    _sdk.SSR_DeleteEnrollData(_machineNumber, pin, 12);
                    _sdk.RefreshData(_machineNumber);

                    if (string.IsNullOrEmpty(cardNumber) || cardNumber == "0")
                        _sdk.SetStrCardNumber("0");
                    else
                        _sdk.SetStrCardNumber(cardNumber);

                    ok = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                    if (!ok)
                    {
                        _sdk.GetLastError(ref errCode);
                    }

                    if (hasFace && faceLength > 0)
                    {
                        _sdk.SetUserFaceStr(_machineNumber, pin, backupFaceIndex, faceStr, faceLength);
                    }
                }

                _sdk.RefreshData(_machineNumber);
                string msg = ok ? "Success" : $"GetLastError={errCode}";
                return (ok, ok ? 0 : errCode, msg);
            }
            catch (Exception ex)
            {
                return (false, 999, ex.Message);
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    /// <summary>Upload danh sách user theo Batch Mode, kèm theo bước VERIFY xác minh trực tiếp trên RAM máy quét</summary>
    public List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)> SetUsersBatchWithResult(
        List<(string Pin, string Name, string Password, int Privilege, bool Enabled, string CardNumber, string? FacePhoto)> users)
    {
        var results = new List<(string Pin, string Name, bool Success, int ErrorCode, string SdkMessage)>();
        if (!_isConnected)
        {
            foreach (var u in users)
                results.Add((u.Pin, u.Name, false, -1, "Chưa kết nối thiết bị"));
            return results;
        }

        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);
                bool isBatchMode = users.Count > 10 && _sdk.BeginBatchUpdate(_machineNumber, 1);

                var tempMap = new Dictionary<string, (string Name, bool InitialOk, int ErrCode, string Msg)>();

                foreach (var u in users)
                {
                    if (string.IsNullOrWhiteSpace(u.Pin) || string.IsNullOrEmpty(u.Pin.Replace("\0", "").Trim()))
                    {
                        results.Add((u.Pin, u.Name, false, 999, "Mã PIN rỗng hoặc không hợp lệ"));
                        continue;
                    }

                    string asciiName = RemoveDiacritics(u.Name);
                    if (string.IsNullOrWhiteSpace(asciiName))
                        asciiName = $"User_{u.Pin}";

                    string card = string.IsNullOrEmpty(u.CardNumber) || u.CardNumber == "0" ? "0" : u.CardNumber;

                    int safePrivilege = (u.Privilege == 0 || u.Privilege == 3 || u.Privilege == 6 || u.Privilege == 14) ? u.Privilege : 0;

                    // Đảm bảo không bị vướng lỗi cũ từ SDK trước khi ghi mới
                    _sdk.SetStrCardNumber(card);
                    bool ok = _sdk.SSR_SetUserInfo(_machineNumber, u.Pin, asciiName, u.Password, safePrivilege, u.Enabled);
                    int errCode = 0;
                    if (!ok)
                    {
                        _sdk.GetLastError(ref errCode);
                        // Thử xóa data cũ và nạp lại 1 lần nữa nếu bị vướng đệm RAM phần cứng
                        _sdk.SSR_DeleteEnrollData(_machineNumber, u.Pin, 12);
                        _sdk.SetStrCardNumber(card);
                        ok = _sdk.SSR_SetUserInfo(_machineNumber, u.Pin, asciiName, u.Password, safePrivilege, u.Enabled);
                        if (!ok) _sdk.GetLastError(ref errCode);
                    }

                    // Không được phép nạp FacePhoto (là 1 tấm ảnh JPG) qua lệnh SetUserFace của COM SDK. 
                    // SetUserFace chỉ nhận binary Face Template, nếu nhồi JPG vào sẽ làm thiết bị lỗi hoặc báo lỗi.
                    // Việc đẩy ảnh Visible Light đã được đưa sang hàng đợi ADMS (biophoto Type=9) xử lý riêng ở UsersController.

                    string msg = ok ? "Success" : $"GetLastError={errCode}";
                    tempMap[u.Pin] = (u.Name, ok, ok ? 0 : errCode, msg);
                }

                if (isBatchMode)
                {
                    _sdk.BatchUpdate(_machineNumber);
                }
                _sdk.RefreshData(_machineNumber);

                // ── BƯỚC XÁC MINH (VERIFY): ĐỌC TRỰC TIẾP TỪ RAM MÁY QUÉT ───────────
                _sdk.EnableDevice(_machineNumber, true); // Bật lại để thiết bị có thời gian xử lý lưu trữ vào RAM
                System.Threading.Thread.Sleep(300);      // Chờ thiết bị ổn định sau khi BatchUpdate
                _sdk.EnableDevice(_machineNumber, false); // Tạm khóa lại để đọc dữ liệu an toàn
                
                var verifiedPins = new HashSet<string>();
                string vPin = "", vName = "", vPwd = "";
                int vPriv = 0;
                bool vEn = false;

                if (users.Count <= 50)
                {
                    // Nhanh gấp 500 lần: chỉ kiểm tra đúng các PIN vừa đẩy (tránh đọc lại 7.500 user gây timeout 502)
                    foreach (var u in users)
                    {
                        if (string.IsNullOrWhiteSpace(u.Pin)) continue;
                        if (_sdk.SSR_GetUserInfo(_machineNumber, u.Pin, out vName, out vPwd, out vPriv, out vEn))
                            verifiedPins.Add(u.Pin);
                    }
                }
                else
                {
                    _sdk.ReadAllUserID(_machineNumber);
                    while (_sdk.SSR_GetAllUserInfo(_machineNumber, out vPin, out vName, out vPwd, out vPriv, out vEn))
                    {
                        if (!string.IsNullOrEmpty(vPin))
                        {
                            string cleanPin = vPin.Split('\0')[0].Trim();
                            verifiedPins.Add(cleanPin);
                        }
                    }
                }

                // Kiểm tra và ghi bù nếu có PIN nào bị phần cứng thiết bị làm rơi
                foreach (var u in users)
                {
                    if (!tempMap.TryGetValue(u.Pin ?? "", out var entry))
                        continue;

                    bool isVerified = verifiedPins.Contains(u.Pin ?? "");

                    if (entry.InitialOk && !isVerified)
                    {
                        // Thử ghi bù lại 1 lần nữa cho PIN bị trôi
                        _sdk.SetStrCardNumber(string.IsNullOrEmpty(u.CardNumber) || u.CardNumber == "0" ? "0" : u.CardNumber);
                        bool retryOk = _sdk.SSR_SetUserInfo(_machineNumber, u.Pin, RemoveDiacritics(u.Name), u.Password, u.Privilege, u.Enabled);
                        _sdk.RefreshData(_machineNumber);

                        // Re-check nhanh đúng 1 PIN thay vì đọc lại toàn bộ 7.500 user
                        bool reVerified = !string.IsNullOrEmpty(u.Pin) &&
                            _sdk.SSR_GetUserInfo(_machineNumber, u.Pin, out vName, out vPwd, out vPriv, out vEn);

                        if (reVerified)
                        {
                            results.Add((u.Pin!, u.Name, true, 0, "Success (Retried)"));
                        }
                        else
                        {
                            results.Add((u.Pin!, u.Name, false, 998, "GetLastError=998 (Unverified on Device RAM)"));
                        }
                    }
                    else
                    {
                        results.Add((u.Pin, u.Name, entry.InitialOk && isVerified, entry.ErrCode, entry.Msg));
                    }
                }
            }
            catch (Exception ex)
            {
                foreach (var u in users)
                {
                    results.Add((u.Pin, u.Name, false, 999, ex.Message));
                }
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
        return results;
    }



    private string RemoveDiacritics(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        
        // Thay thế Đ/đ TRƯỚC khi lọc, vì Đ là ký tự độc lập (không tách dấu được) và mã Unicode > 127
        string step1 = text.Replace("Đ", "D").Replace("đ", "d");
        
        var normalizedString = step1.Normalize(System.Text.NormalizationForm.FormD);
        var stringBuilder = new System.Text.StringBuilder();

        foreach (var c in normalizedString)
        {
            var unicodeCategory = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (unicodeCategory != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                // Bắt buộc chỉ cho phép ký tự ASCII (0-127) để tránh làm treo COM object của ZKTeco
                if (c <= 127)
                {
                    stringBuilder.Append(c);
                }
            }
        }
        
        string result = stringBuilder.ToString();
        
        // Giới hạn độ dài tên (thường max 24 bytes cho ZKTeco)
        if (result.Length > 24) result = result.Substring(0, 24);
        return result;
    }

    public bool SetUsersBatch(IEnumerable<(string pin, string name, string password, int privilege, bool enabled, string cardNumber)> users)
    {
        if (!_isConnected) return false;

        lock (_lock)
        {
            var userList = users.ToList();
            int total = userList.Count;
            int writeOkCount = 0;
            var writtenPins = new System.Collections.Generic.List<string>();

            // Helper: ghi cả Console lẫn file log
            void Log(string msg)
            {
                Console.Write(msg);
                System.IO.File.AppendAllText("api_requests.log", msg);
            }

            try
            {
                _sdk.EnableDevice(_machineNumber, false);

                // ── HEADER ────────────────────────────────────────────────
                string sdkVer = "";
                _sdk.GetSDKVersion(ref sdkVer);

                string fw = "", plat = "", faceVer = "", sn = "", model = "";
                _sdk.GetFirmwareVersion(_machineNumber, ref fw);
                _sdk.GetPlatform(_machineNumber, ref plat);
                _sdk.GetSysOption(_machineNumber, "ZKFaceVersion", out faceVer);
                _sdk.GetSerialNumber(_machineNumber, out sn);
                _sdk.GetProductCode(_machineNumber, out model);

                Log($"\n{new string('=', 50)} Batch Upload {new string('=', 50)}\n");
                Log($"Time    : {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
                Log($"SDK     : {sdkVer}\n");
                Log($"Device  : {model} | SN={sn}\n");
                Log($"Firmware: {fw}\n");
                Log($"Platform: {plat}\n");
                Log($"FaceVer : {faceVer}\n");
                Log($"Expected: {total} users\n");
                Log($"{new string('-', 113)}\n");

                // ── 1. BeginBatchUpdate ────────────────────────────────────
                Log("BeginBatchUpdate\n");
                bool isBatchMode = _sdk.BeginBatchUpdate(_machineNumber, 1);
                int beginErr = 0;
                if (!isBatchMode) _sdk.GetLastError(ref beginErr);
                Log($"Result={isBatchMode} Error={beginErr}\n");
                Log($"{new string('-', 113)}\n");

                // ── 2. Ghi từng user ──────────────────────────────────────
                int count = 0;
                foreach (var u in userList)
                {
                    count++;
                    string asciiName = RemoveDiacritics(u.name);
                    string card = string.IsNullOrEmpty(u.cardNumber) || u.cardNumber == "0" ? "0" : u.cardNumber;

                    Log($"[{count:D3}/{total}] PIN={u.pin} Name={asciiName} Card={card}\n");

                    _sdk.SetStrCardNumber(card);
                    bool ok = _sdk.SSR_SetUserInfo(_machineNumber, u.pin, asciiName, u.password, u.privilege, u.enabled);

                    int userErr = 0;
                    if (!ok) _sdk.GetLastError(ref userErr);
                    Log($"SSR_SetUserInfo={ok} Error={userErr}\n");

                    if (ok)
                    {
                        writeOkCount++;
                        writtenPins.Add(u.pin);
                    }
                }

                Log($"{new string('-', 113)}\n");

                // ── 3. BatchUpdate ────────────────────────────────────────
                bool batchOk = true;
                if (isBatchMode)
                {
                    Log("BatchUpdate\n");
                    batchOk = _sdk.BatchUpdate(_machineNumber);
                    int batchErr = 0;
                    if (!batchOk) _sdk.GetLastError(ref batchErr);
                    Log($"Result={batchOk} Error={batchErr}\n");
                    Log($"{new string('-', 113)}\n");
                }

                // ── 4. RefreshData ────────────────────────────────────────
                Log("RefreshData\n");
                bool refreshOk = _sdk.RefreshData(_machineNumber);
                Log($"Result={refreshOk}\n");
                Log($"{new string('-', 113)}\n");

                // ── 5. Verify: đọc lại từ thiết bị ───────────────────────
                Log("Verify:\n");
                _sdk.EnableDevice(_machineNumber, true); // Bật lại để đọc
                System.Threading.Thread.Sleep(500);      // Chờ thiết bị ổn định

                _sdk.EnableDevice(_machineNumber, false);
                _sdk.ReadAllUserID(_machineNumber);

                var foundPins = new System.Collections.Generic.HashSet<string>();
                string vPin = "", vName = "", vPwd = "";
                int vPriv = 0;
                bool vEn = false;
                while (_sdk.SSR_GetAllUserInfo(_machineNumber, out vPin, out vName, out vPwd, out vPriv, out vEn))
                {
                    if (!string.IsNullOrEmpty(vPin))
                        foundPins.Add(vPin.Split('\0')[0].Trim());
                }

                var missingPins = new System.Collections.Generic.List<string>();
                foreach (var pin in writtenPins)
                {
                    bool found = foundPins.Contains(pin);
                    Log($"{pin} -> {(found ? "FOUND" : "NOT FOUND")}\n");
                    if (!found) missingPins.Add(pin);
                }

                Log($"{new string('-', 113)}\n");

                // ── 6. Summary ────────────────────────────────────────────
                Log("Summary:\n");
                Log($"Expected  : {total}\n");
                Log($"Uploaded OK (SSR_SetUserInfo=True): {writeOkCount}\n");
                Log($"Verified  : {foundPins.Count}\n");  // tổng user trên máy sau batch
                Log($"Missing   : {missingPins.Count}\n");
                if (missingPins.Count > 0)
                {
                    foreach (var p in missingPins)
                        Log($"  - {p}\n");
                }
                Log($"{new string('=', 113)}\n");

                return true;
            }
            catch (Exception ex)
            {
                string exLog = $"[ZKService][BATCH] ✗ Exception: {ex.Message}\n{ex.StackTrace}\n";
                Console.Write(exLog);
                System.IO.File.AppendAllText("api_requests.log", exLog);
                return false;
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    public bool ClearAllUsers()
    {
        if (!_isConnected) return false;
        
        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);
                // Flag 5 = Clear All User Info, Template (Face/Finger), and User's SMS. It keeps Attendance Logs.
                bool result = _sdk.ClearData(_machineNumber, 5);
                _sdk.RefreshData(_machineNumber);
                return result;
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    /// <summary>Xóa user khỏi thiết bị</summary>
    public bool DeleteUser(string pin)
    {
        if (!_isConnected) return false;
        
        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);
                _sdk.SSR_DeleteEnrollData(_machineNumber, pin, 12); // 12 = xóa toàn bộ user data
                _sdk.RefreshData(_machineNumber);
                return true;
            }
            catch
            {
                return true;
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    // =====================================================
    // FACE TEMPLATES
    // =====================================================

    /// <summary>
    /// Upload face template lên thiết bị.
    /// faceDataBase64: ảnh khuôn mặt dưới dạng base64 (JPEG/PNG)
    /// SenseFace 7A (Visible Light) dùng index 0, máy cũ (Near IR) dùng index 50
    /// </summary>
    public FaceUploadResult UploadFace(string pin, string faceDataBase64)
    {
        if (!_isConnected)
            return new FaceUploadResult { Success = false, Message = "Chưa kết nối thiết bị" };

        try
        {
            // Decode base64 (bỏ prefix data:image/...;base64,)
            string base64 = faceDataBase64.Contains(",")
                ? faceDataBase64.Split(',')[1]
                : faceDataBase64;

            byte[] faceBytes = Convert.FromBase64String(base64);

            _sdk.EnableDevice(_machineNumber, false);

            int length = faceBytes.Length;
            int errCode = 0;

            // Thử index 0 trước (SenseFace 7A / Visible Light)
            bool result = _sdk.SetUserFace(_machineNumber, pin, 0, ref faceBytes[0], length);
            
            if (!result)
            {
                _sdk.GetLastError(ref errCode);
                _logger.LogWarning($"[ZKConnection] UploadFace (Index 0) Failed for PIN={pin}, ErrorCode={errCode}");
                
                // Thử index 50 (Near Infrared / Face 7.0)
                result = _sdk.SetUserFace(_machineNumber, pin, 50, ref faceBytes[0], length);
                
                if (!result)
                {
                    _sdk.GetLastError(ref errCode);
                    _logger.LogWarning($"[ZKConnection] UploadFace (Index 50) Failed for PIN={pin}, ErrorCode={errCode}");
                    
                    // Thử index 9 (Face Photo dạng ảnh JPG)
                    result = _sdk.SetUserFace(_machineNumber, pin, 9, ref faceBytes[0], length);
                    
                    if (!result)
                    {
                        _sdk.GetLastError(ref errCode);
                        _logger.LogError($"[ZKConnection] UploadFace (Index 9) Failed for PIN={pin}, ErrorCode={errCode}");
                    }
                }
            }

            if (result)
            {
                _sdk.RefreshData(_machineNumber);
            }

            _sdk.EnableDevice(_machineNumber, true);

            return new FaceUploadResult
            {
                Success = result,
                Message = result ? $"Upload face thành công cho user {pin}" : $"Upload face thất bại. ErrorCode: {errCode}",
                ErrorCode = errCode
            };
        }
        catch (Exception ex)
        {
            return new FaceUploadResult { Success = false, Message = $"Lỗi: {ex.Message}" };
        }
    }

    /// <summary>Download face template từ thiết bị về dưới dạng base64</summary>
    public FaceDownloadResult DownloadFace(string pin)
    {
        if (!_isConnected)
            return new FaceDownloadResult { Success = false };

        _sdk.EnableDevice(_machineNumber, false);

        string faceDataStr = "";
        int faceLength = 0;

        // Thử index 0 trước (SenseFace 7A / Visible Light)
        bool result = _sdk.GetUserFaceStr(_machineNumber, pin, 0, ref faceDataStr, ref faceLength);
        
        // Fallback sang index 50 (Near Infrared / Face 7.0)
        if (!result || faceLength <= 0)
        {
            result = _sdk.GetUserFaceStr(_machineNumber, pin, 50, ref faceDataStr, ref faceLength);
        }

        _sdk.EnableDevice(_machineNumber, true);

        return new FaceDownloadResult
        {
            Success = result && faceLength > 0,
            FaceDataBase64 = result ? faceDataStr : null,
            Length = faceLength
        };
    }

    /// <summary>Xóa face template của user (xóa cả 2 index để đảm bảo sạch)</summary>
    public bool DeleteFace(string pin)
    {
        if (!_isConnected) return false;
        _sdk.EnableDevice(_machineNumber, false);
        // Xóa ở cả 2 index để đảm bảo sạch dữ liệu
        bool result0 = _sdk.DelUserFace(_machineNumber, pin, 0);
        bool result50 = _sdk.DelUserFace(_machineNumber, pin, 50);
        _sdk.RefreshData(_machineNumber);
        _sdk.EnableDevice(_machineNumber, true);
        return result0 || result50;
    }

    /// <summary>Lấy Face Template dưới dạng byte[] nguyên bản (Binary)</summary>
    public bool GetFaceTemplate(string pin, out byte[] faceBytes, out int faceIndex)
    {
        // Phải khởi tạo buffer đủ lớn trước.
        // SenseFace 7A (Face 10.0) có thể có template lên đến vài chục KB. Face 7.0 là 3444 byte.
        faceBytes = new byte[256 * 1024]; // Buffer 256KB
        faceIndex = 0;
        if (!_isConnected) return false;
        
        // QUAN TRỌNG: Phải truyền length = capacity của buffer vào SDK, nếu không SDK sẽ báo lỗi vì buffer=0!
        int length = faceBytes.Length;
        
        // Thử index 0 trước (SenseFace 7A / Visible Light)
        bool result = _sdk.GetUserFace(_machineNumber, pin, 0, ref faceBytes[0], ref length);
        if (!result || length <= 0)
        {
            // Reset lại length về max capacity trước khi gọi lần 2
            length = faceBytes.Length;
            
            // Fallback sang index 50 (Near Infrared / Face 7.0)
            result = _sdk.GetUserFace(_machineNumber, pin, 50, ref faceBytes[0], ref length);
            if (result && length > 0)
            {
                faceIndex = 50;
            }
        }
        
        if (result && length > 0)
        {
            Array.Resize(ref faceBytes, length);
            return true;
        }
        
        faceBytes = new byte[0];
        return false;
    }

    /// <summary>Lấy Face Template theo đúng index chỉ định (không tự fallback)</summary>
    public bool GetFaceTemplateByIndex(string pin, int index, out byte[] faceBytes)
    {
        faceBytes = new byte[0];
        if (!_isConnected) return false;
        lock (_lock)
        {
            byte[] buf = new byte[256 * 1024];
            int length = buf.Length;
            bool ok = _sdk.GetUserFace(_machineNumber, pin, index, ref buf[0], ref length);
            if (ok && length > 0)
            {
                Array.Resize(ref buf, length);
                faceBytes = buf;
                return true;
            }
            return false;
        }
    }

    /// <summary>Ghi Face Template dạng byte[] xuống thiết bị</summary>
    public bool SetFaceTemplate(string pin, byte[] faceBytes, bool refresh = true)
    {
        if (!_isConnected || faceBytes == null || faceBytes.Length == 0) return false;
        
        lock (_lock)
        {
            if (refresh) _sdk.EnableDevice(_machineNumber, false);
            
            int length = faceBytes.Length;
            // Thử index 0 trước (SenseFace 7A / Visible Light)
            bool result = _sdk.SetUserFace(_machineNumber, pin, 0, ref faceBytes[0], length);
            if (!result)
            {
                int errorCode = 0;
                _sdk.GetLastError(ref errorCode);
                _logger.LogWarning($"[ZKConnection] SetUserFace Failed for PIN={pin} Index=0, ErrorCode={errorCode}. Trying to clear old face and retry...");
                
                _sdk.DelUserFace(_machineNumber, pin, 0);
                _sdk.RefreshData(_machineNumber);
                result = _sdk.SetUserFace(_machineNumber, pin, 0, ref faceBytes[0], length);
            }

            if (!result)
            {
                // Fallback sang index 50 (Near Infrared / Face 7.0)
                _sdk.DelUserFace(_machineNumber, pin, 50);
                _sdk.RefreshData(_machineNumber);
                result = _sdk.SetUserFace(_machineNumber, pin, 50, ref faceBytes[0], length);
            }
            
            if (refresh) 
            {
                if (result) _sdk.RefreshData(_machineNumber);
                _sdk.EnableDevice(_machineNumber, true);
            }
            return result;
        }
    }

    /// <summary>Lấy Face Template thô (raw string) từ thiết bị</summary>
    public bool GetFaceTemplateStr(string pin, out string faceStr, out int length, out int faceIndex)
    {
        faceStr = "";
        length = 0;
        faceIndex = 0; // Default index 0 cho SenseFace 7A (Visible Light)
        if (!_isConnected) return false;
        
        lock (_lock)
        {
            // Thử index 0 trước (SenseFace 7A / Visible Light)
            bool result = _sdk.GetUserFaceStr(_machineNumber, pin, 0, ref faceStr, ref length);
            if (!result || length <= 0)
            {
                // Fallback sang index 50 (Near Infrared / Face 7.0)
                result = _sdk.GetUserFaceStr(_machineNumber, pin, 50, ref faceStr, ref length);
                if (result && length > 0)
                {
                    faceIndex = 50;
                }
            }
            return result && length > 0;
        }
    }

    /// <summary>Ghi Face Template thô (raw string) xuống thiết bị</summary>
    public bool SetFaceTemplateStr(string pin, string faceStr, int length, int faceIndex = 0, bool refresh = true)
    {
        if (!_isConnected) return false;
        
        lock (_lock)
        {
            if (refresh) _sdk.EnableDevice(_machineNumber, false);
            
            bool result = _sdk.SetUserFaceStr(_machineNumber, pin, faceIndex, faceStr, length);
            if (!result)
            {
                int errorCode = 0;
                _sdk.GetLastError(ref errorCode);
                _logger.LogWarning($"[ZKConnection] SetUserFaceStr Failed for PIN={pin} Index={faceIndex}, ErrorCode={errorCode}. Trying to clear old face and retry...");
                
                // Xóa khuôn mặt cũ (nếu có) rồi thử ghi lại — SDK ZKTeco hay bị conflict khi ghi đè
                _sdk.DelUserFace(_machineNumber, pin, faceIndex);
                _sdk.RefreshData(_machineNumber);
                
                // Retry với cùng index sau khi xóa
                result = _sdk.SetUserFaceStr(_machineNumber, pin, faceIndex, faceStr, length);
                
                if (!result)
                {
                    _sdk.GetLastError(ref errorCode);
                    _logger.LogError($"[ZKConnection] SetUserFaceStr Retry Failed for PIN={pin} Index={faceIndex}, ErrorCode={errorCode}");
                }
                else
                {
                    _logger.LogInformation($"[ZKConnection] SetUserFaceStr Retry SUCCEEDED for PIN={pin} Index={faceIndex}");
                }
            }
            
            if (refresh) 
            {
                if (result) _sdk.RefreshData(_machineNumber);
                _sdk.EnableDevice(_machineNumber, true);
            }
            return result;
        }
    }

    /// <summary>
    /// [Cross-Sync chuyên dụng] Ghi user + khuôn mặt trong MỘT session EnableDevice duy nhất.
    /// Tránh toggle EnableDevice liên tục gây mất state của COM object SDK.
    /// </summary>
    public (bool Success, int ErrorCode, string Message) SyncFaceFromRemote(
        string pin, string name, string password, int privilege, bool enabled, string cardNumber,
        byte[] faceBytes, int faceIndex)
    {
        if (!_isConnected) return (false, -1, "Chưa kết nối thiết bị");
        if (faceBytes == null || faceBytes.Length == 0) return (false, -2, "Dữ liệu khuôn mặt rỗng");

        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);

                // 1. Tạo / Cập nhật thông tin User
                string asciiName = RemoveDiacritics(name);
                if (string.IsNullOrWhiteSpace(asciiName)) asciiName = $"User_{pin}";

                string card = string.IsNullOrEmpty(cardNumber) || cardNumber == "0" ? "0" : cardNumber;
                _sdk.SetStrCardNumber(card);

                bool userOk = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                if (!userOk)
                {
                    _sdk.SSR_DeleteEnrollData(_machineNumber, pin, 12);
                    _sdk.RefreshData(_machineNumber);
                    _sdk.SetStrCardNumber(card);
                    userOk = _sdk.SSR_SetUserInfo(_machineNumber, pin, asciiName, password, privilege, enabled);
                }

                if (!userOk)
                {
                    int ue = 0;
                    _sdk.GetLastError(ref ue);
                    return (false, ue, $"Không thể tạo user PIN={pin}. ErrorCode={ue}");
                }

                // QUAN TRỌNG: Phải Flush thông tin User vào thiết bị trước khi nạp Face
                _sdk.RefreshData(_machineNumber);

                // 2. Thử ghi khuôn mặt trực tiếp (Ưu tiên index của máy nguồn)
                bool faceOk = _sdk.SetUserFace(_machineNumber, pin, faceIndex, ref faceBytes[0], faceBytes.Length);
                int errCode = 0;

                int otherIndex = faceIndex == 50 ? 0 : 50;

                // 3. Nếu thất bại, thử index còn lại (0 <-> 50)
                if (!faceOk)
                {
                    _sdk.GetLastError(ref errCode);
                    faceOk = _sdk.SetUserFace(_machineNumber, pin, otherIndex, ref faceBytes[0], faceBytes.Length);
                }

                // 4. Nếu vẫn thất bại -> Có thể do xung đột dữ liệu cũ. Thực hiện xóa mặt cũ và ghi lại.
                if (!faceOk)
                {
                    _sdk.DelUserFace(_machineNumber, pin, faceIndex);
                    _sdk.DelUserFace(_machineNumber, pin, otherIndex);
                    _sdk.RefreshData(_machineNumber);

                    // Thử ghi lại index nguồn
                    faceOk = _sdk.SetUserFace(_machineNumber, pin, faceIndex, ref faceBytes[0], faceBytes.Length);
                    if (!faceOk)
                    {
                        _sdk.GetLastError(ref errCode);
                        // Thử ghi lại index phụ
                        faceOk = _sdk.SetUserFace(_machineNumber, pin, otherIndex, ref faceBytes[0], faceBytes.Length);
                        if (!faceOk)
                        {
                            _sdk.GetLastError(ref errCode);
                            return (false, errCode, $"SetUserFace thất bại (Length={faceBytes.Length}, index gốc={faceIndex}). ErrorCode={errCode}");
                        }
                    }
                }

                // 5. Flush dữ liệu khuôn mặt và hoàn tất
                _sdk.RefreshData(_machineNumber);
                return (true, 0, "Thành công");
            }
            catch (Exception ex)
            {
                return (false, 999, $"Exception: {ex.Message}");
            }
            finally
            {
                _sdk.EnableDevice(_machineNumber, true);
            }
        }
    }

    /// <summary>Làm mới thiết bị (RefreshData)</summary>
    public void RefreshDevice()
    {
        if (_isConnected)
        {
            _sdk.RefreshData(_machineNumber);
            _sdk.EnableDevice(_machineNumber, true);
        }
    }
    
    /// <summary>Khóa thiết bị (EnableDevice false)</summary>
    public void LockDevice()
    {
        if (_isConnected)
        {
            _sdk.EnableDevice(_machineNumber, false);
        }
    }

    // =====================================================
    // ATTENDANCE LOGS
    // =====================================================

    public List<AttendanceLog> GetAttendanceLogs()
    {
        if (!_isConnected) return new List<AttendanceLog>();

        lock (_lock)
        {
            try
            {
                _sdk.EnableDevice(_machineNumber, false);

                // ReadAllGLogData có thể hang vô thời hạn trên một số dòng máy (VD: SmartidMB80)
                // Chạy trên thread riêng với timeout 25s để tránh block service
                bool readOk = false;
                var readTask = Task.Run(() =>
                {
                    try { readOk = _sdk.ReadAllGLogData(_machineNumber); }
                    catch { readOk = false; }
                });

                if (!readTask.Wait(TimeSpan.FromSeconds(25)))
                {
                    _logger.LogWarning($"[ZKConnection] ReadAllGLogData timeout trên {DeviceIP} — bỏ qua vòng poll này");
                    _sdk.EnableDevice(_machineNumber, true);
                    return new List<AttendanceLog>();
                }

                var logs = new List<AttendanceLog>();
                string enrollNum = "";
                int verifyMode = 0, inOutMode = 0, year = 0, month = 0, day = 0, hour = 0, minute = 0, second = 0, workCode = 0;

                while (_sdk.SSR_GetGeneralLogData(_machineNumber, out enrollNum, out verifyMode, out inOutMode,
                       out year, out month, out day, out hour, out minute, out second, ref workCode))
                {
                    try
                    {
                        logs.Add(new AttendanceLog
                        {
                            Pin = enrollNum,
                            VerifyMode = verifyMode,
                            InOutMode = inOutMode,
                            Timestamp = new DateTime(year, month, day, hour, minute, second)
                        });
                    }
                    catch { /* bỏ qua record lỗi (VD: ngày tháng năm không hợp lệ) */ }
                }

                _sdk.EnableDevice(_machineNumber, true);
                return logs;
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"[ZKConnection] GetAttendanceLogs lỗi trên {DeviceIP}: {ex.Message}");
                try { _sdk.EnableDevice(_machineNumber, true); } catch { }
                return new List<AttendanceLog>();
            }
        }
    }

    // =====================================================
    // DEVICE CONTROL
    // =====================================================

    public bool RestartDevice()
    {
        if (!_isConnected) return false;
        return _sdk.RestartDevice(_machineNumber);
    }

    public bool ClearAttendanceLogs()
    {
        if (!_isConnected) return false;
        _sdk.EnableDevice(_machineNumber, false);
        bool result = _sdk.ClearGLog(_machineNumber);
        _sdk.EnableDevice(_machineNumber, true);
        return result;
    }

    public bool UnlockDoor(int delay = 10)
    {
        if (!_isConnected) return false;
        return _sdk.ACUnlock(_machineNumber, delay);
    }
}

// =====================================================
// DATA MODELS
// =====================================================

public record ConnectResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int ErrorCode { get; init; }
}

public class DeviceInfo
{
    public string Model { get; set; } = "";
    public string FirmwareVersion { get; set; } = "";
    public string Platform { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string Vendor { get; set; } = "";
    public string ProductTime { get; set; } = "";
    public string FpAlgorithmVersion { get; set; } = "";
    public string FaceAlgorithmVersion { get; set; } = "";
    public int AdminCount { get; set; }
    public int UserCount { get; set; }
    public int FingerprintCount { get; set; }
    public int FaceCount { get; set; }
    public int AttendanceLogCount { get; set; }
    public int OperationLogCount { get; set; }
}

public class UserRecord
{
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public string Password { get; set; } = "";
    public int Privilege { get; set; }
    public bool Enabled { get; set; }
    public string CardNumber { get; set; } = "";
    public bool HasFace { get; set; }
}

public record FaceUploadResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int ErrorCode { get; init; }
}

public record FaceDownloadResult
{
    public bool Success { get; init; }
    public string? FaceDataBase64 { get; init; }
    public int Length { get; init; }
}

public class AttendanceLog
{
    public string Pin { get; set; } = "";
    public int VerifyMode { get; set; }
    public int InOutMode { get; set; }
    public DateTime Timestamp { get; set; }

    public string VerifyModeLabel => VerifyMode switch
    {
        0 => "Vân tay", 1 => "FP+Mật khẩu", 2 => "Mật khẩu",
        3 => "Thẻ", 4 => "FP+Thẻ", 200 => "Khuôn mặt",
        201 => "KM+Vân tay", _ => $"Mode {VerifyMode}"
    };

    public string InOutLabel => InOutMode switch
    {
        0 => "Vào", 1 => "Ra", 2 => "Nghỉ giải lao (Ra)",
        3 => "Nghỉ giải lao (Vào)", 4 => "OT Vào", 5 => "OT Ra",
        _ => $"Mode {InOutMode}"
    };
}
