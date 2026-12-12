// =====================================================
// UsersController.cs - CRUD người dùng & Batch Sync với ZKTeco
// =====================================================

using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;
using ZKFaceAPI.Services;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly ZKService _zk;
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private static readonly object _fileLock = new object();

    public UsersController(ZKService zk, AppDbContext db, IMemoryCache cache)
    {
        _zk = zk;
        _db = db;
        _cache = cache;
    }

    private static void AppendLogToFile(string logMessage)
    {
        try
        {
            var logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");
            lock (_fileLock)
            {
                System.IO.File.AppendAllText(logPath, logMessage);
            }
        }
        catch
        {
            // Ignore file write errors if restricted
        }
    }

    /// <summary>GET /api/users — Đọc tất cả user từ thiết bị</summary>
    [HttpGet]
    public IActionResult GetAll()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
        try
        {
            var lazyUsers = _cache.GetOrCreate("LazyUsers", entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
                return new Lazy<List<ZKFaceAPI.Services.UserRecord>>(() => _zk.GetAllUsers());
            });
            var users = lazyUsers!.Value;
            
            // Đắp dữ liệu HasFace và Name (đầy đủ dấu/dài) từ MySQL vào danh sách siêu nhanh
            var dbUsersInfo = _db.Users.Select(u => new { u.Pin, u.HasFace, u.Name }).ToDictionary(u => u.Pin);
            foreach (var user in users)
            {
                if (dbUsersInfo.TryGetValue(user.Pin, out var dbU))
                {
                    user.HasFace = dbU.HasFace;
                    // Lấy tên đầy đủ từ DB để đè lên tên bị mất/cụt do giới hạn 24 ký tự của SDK
                    if (!string.IsNullOrEmpty(dbU.Name))
                    {
                        user.Name = dbU.Name;
                    }
                }
            }

            return Ok(new { success = true, count = users.Count, data = users });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/users/test-face — Test SDK CheckUserFace</summary>
    [HttpGet("test-face")]
    public IActionResult TestFace([FromQuery] string pin = "8817769")
    {
        return Ok(new { success = false, message = "Test endpoint disabled for multi-device manager" });
    }

    /// <summary>GET /api/users/retro-fix — Phục hồi tự động trạng thái HasFace từ lịch sử chấm công</summary>
    [HttpGet("retro-fix")]
    public IActionResult RetroFixFaces()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
            
        try
        {
            var logs = _zk.GetAttendanceLogs();
            
            // Tìm tất cả các PIN có chấm công bằng khuôn mặt (15 hoặc 200)
            var facePins = logs.Where(l => l.VerifyMode == 15 || l.VerifyMode == 200)
                               .Select(l => l.Pin)
                               .Distinct()
                               .ToList();
                               
            var usersToUpdate = _db.Users.Where(u => facePins.Contains(u.Pin) && !u.HasFace).ToList();
            
            foreach(var u in usersToUpdate)
            {
                u.HasFace = true;
            }
            
            int affected = _db.SaveChanges();
            
            return Ok(new {
                success = true,
                message = $"Đã phát hiện {facePins.Count} người từng quét mặt trong lịch sử. Đã phục hồi (bật HasFace=true) thành công cho {affected} người bị hàm Sync làm mù!",
                fixedPins = usersToUpdate.Select(u => u.Pin)
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/users/import-faces-from-folder — Quét thư mục ảnh từ USB để cập nhật HasFace = true</summary>
    [HttpGet("import-faces-from-folder")]
    public IActionResult ImportFacesFromFolder([FromQuery] string folderPath = @"D:\Workspace\Standalone SDK\data-zkface\biophoto\face")
    {
        try
        {
            if (!System.IO.Directory.Exists(folderPath))
            {
                return BadRequest(new { success = false, message = $"Thư mục không tồn tại: {folderPath}" });
            }

            var files = System.IO.Directory.GetFiles(folderPath, "*.jpg");
            var pins = files.Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).ToList();

            var usersToUpdate = _db.Users.Where(u => pins.Contains(u.Pin) && !u.HasFace).ToList();
            
            foreach (var u in usersToUpdate)
            {
                u.HasFace = true;
            }

            int affected = _db.SaveChanges();

            return Ok(new {
                success = true,
                message = $"Tìm thấy {files.Length} ảnh khuôn mặt. Đã cập nhật thành công (HasFace=true) cho {affected} sinh viên!",
                totalPhotos = files.Length,
                updatedUsersCount = affected
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/users/find-missing — Tìm người dùng có trong MySQL nhưng KHÔNG CÓ trên máy chấm công</summary>
    [HttpGet("find-missing")]
    public IActionResult FindMissing()
    {
        try
        {
            if (!_zk.IsConnected)
                return BadRequest(new { success = false, message = "Chưa kết nối thiết bị ZKTeco" });

            // 1. Lấy danh sách PIN từ máy chấm công
            var zkUsers = _zk.GetAllUsers();
            var zkPins = zkUsers.Select(u => u.Pin).ToHashSet();

            // 2. Lấy danh sách PIN từ MySQL
            var dbUsers = _db.Users.Select(u => new { u.Pin, u.Name }).ToList();

            // 3. Tìm ra những người có trong DB nhưng không có trên máy
            var missingUsers = dbUsers.Where(u => !zkPins.Contains(u.Pin)).ToList();

            return Ok(new {
                success = true,
                zkCount = zkUsers.Count,
                dbCount = dbUsers.Count,
                missingCount = missingUsers.Count,
                missingUsers = missingUsers
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>POST /api/users — Upload 1 user lên thiết bị và lưu vào DB</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest req)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        var (ok, errCode, sdkMsg) = _zk.SetUserWithResult(req.Pin, req.Name, req.Password ?? "", req.Privilege, req.Enabled, req.CardNumber ?? "");
        
        // Bù trừ lỗi 998 (Unverified on Device RAM) của SenseFace 7A vì ADMS sẽ lo phần còn lại
        if (!ok && errCode == 998 && sdkMsg != null && sdkMsg.Contains("Unverified on Device RAM"))
        {
            ok = true;
            sdkMsg = "SDK Failed (998) but ADMS fallback will sync it.";
        }
        
        var existing = await _db.Users.FirstOrDefaultAsync(u => u.Pin == req.Pin);
        if (existing == null)
        {
            _db.Users.Add(new UserEntity
            {
                Id = !string.IsNullOrEmpty(req.Id) ? req.Id : Guid.NewGuid().ToString("N"),
                Pin = req.Pin,
                Name = req.Name,
                Role = req.Role ?? "Student",
                Mssv = req.Mssv,
                ClassName = req.ClassName,
                Dob = req.Dob,
                Privilege = req.Privilege,
                Enabled = req.Enabled,
                Password = req.Password ?? "",
                CardNumber = req.CardNumber ?? "",
                Synced = ok,
                SyncStatus = ok ? SyncStatus.Success : SyncStatus.Failed,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existing.Name = req.Name;
            existing.Role = req.Role ?? existing.Role;
            existing.Mssv = req.Mssv ?? existing.Mssv;
            existing.ClassName = req.ClassName ?? existing.ClassName;
            existing.Dob = req.Dob ?? existing.Dob;
            existing.Privilege = req.Privilege;
            existing.Enabled = req.Enabled;
            existing.Password = req.Password ?? "";
            existing.CardNumber = req.CardNumber ?? "";
            existing.Synced = ok;
            existing.SyncStatus = ok ? SyncStatus.Success : SyncStatus.Failed;
            existing.UpdatedAt = DateTime.UtcNow;
            _db.Users.Update(existing);
        }
        await _db.SaveChangesAsync();

        if (ok)
        {
            try
            {
                var admsQueue = HttpContext.RequestServices.GetService(typeof(ZKFaceAPI.Services.ADMSQueueService)) as ZKFaceAPI.Services.ADMSQueueService;
                if (admsQueue != null)
                {
                    string safeName = (req.Name ?? "").Replace("Đ", "D").Replace("đ", "d").Normalize(System.Text.NormalizationForm.FormD);
                    safeName = new string(safeName.Where(c => c <= 127).ToArray());
                    string userInfoCmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE userinfo PIN={req.Pin}\tName={safeName}\tPri={req.Privilege}\tPasswd={req.Password ?? ""}\tCard={req.CardNumber ?? ""}\tGrp=1\tTZ=0000000000000000\tVerify=0\tViceCard=\tExpires=0\tStartDatetime=0\tEndDatetime=0";
                    admsQueue.BroadcastCommand(userInfoCmd, excludeSn: null);

                    if (!string.IsNullOrEmpty(req.FacePhoto))
                    {
                        string base64 = req.FacePhoto.Contains(",") ? req.FacePhoto.Split(',')[1] : req.FacePhoto;
                        byte[] imageBytes = System.Convert.FromBase64String(base64);
                        string photoCmd = $"C:{DateTime.Now.Ticks + 1}:DATA UPDATE biophoto PIN={req.Pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                        admsQueue.BroadcastCommand(photoCmd, excludeSn: null);
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [UserCreate] Error pushing ADMS for PIN={req.Pin}: {ex.Message}\n");
            }
        }

        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Single User Create: PIN={req.Pin} Name={req.Name} Result={ok} ErrorCode={errCode} Msg={sdkMsg}\n");
        return Ok(new { success = ok, errorCode = errCode, sdkMessage = sdkMsg, message = ok ? $"Đã thêm user {req.Name}" : $"Thêm user thất bại: {sdkMsg}" });
    }

    /// <summary>PUT /api/users/{pin} — Cập nhật user trên thiết bị và DB</summary>
    [HttpPut("{pin}")]
    public async Task<IActionResult> Update(string pin, [FromBody] CreateUserRequest req)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        var (ok, errCode, sdkMsg) = _zk.SetUserWithResult(pin, req.Name, req.Password ?? "", req.Privilege, req.Enabled, req.CardNumber ?? "");
        
        if (!ok && errCode == 998 && sdkMsg != null && sdkMsg.Contains("Unverified on Device RAM"))
        {
            ok = true;
            sdkMsg = "SDK Failed (998) but ADMS fallback will sync it.";
        }
        
        var existing = await _db.Users.FirstOrDefaultAsync(u => u.Pin == pin);
        if (existing != null)
        {
            existing.Name = req.Name;
            existing.Role = req.Role ?? existing.Role;
            existing.Mssv = req.Mssv ?? existing.Mssv;
            existing.ClassName = req.ClassName ?? existing.ClassName;
            existing.Dob = req.Dob ?? existing.Dob;
            existing.Privilege = req.Privilege;
            existing.Enabled = req.Enabled;
            existing.Password = req.Password ?? "";
            existing.CardNumber = req.CardNumber ?? "";
            existing.Synced = ok;
            existing.SyncStatus = ok ? SyncStatus.Success : SyncStatus.Failed;
            existing.UpdatedAt = DateTime.UtcNow;
            _db.Users.Update(existing);
            await _db.SaveChangesAsync();
        }

        if (ok)
        {
            try
            {
                var admsQueue = HttpContext.RequestServices.GetService(typeof(ZKFaceAPI.Services.ADMSQueueService)) as ZKFaceAPI.Services.ADMSQueueService;
                if (admsQueue != null)
                {
                    string safeName = (req.Name ?? "").Replace("Đ", "D").Replace("đ", "d").Normalize(System.Text.NormalizationForm.FormD);
                    safeName = new string(safeName.Where(c => c <= 127).ToArray());
                    string userInfoCmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE userinfo PIN={pin}\tName={safeName}\tPri={req.Privilege}\tPasswd={req.Password ?? ""}\tCard={req.CardNumber ?? ""}\tGrp=1\tTZ=0000000000000000\tVerify=0\tViceCard=\tExpires=0\tStartDatetime=0\tEndDatetime=0";
                    admsQueue.BroadcastCommand(userInfoCmd, excludeSn: null);

                    if (!string.IsNullOrEmpty(req.FacePhoto))
                    {
                        string base64 = req.FacePhoto.Contains(",") ? req.FacePhoto.Split(',')[1] : req.FacePhoto;
                        byte[] imageBytes = System.Convert.FromBase64String(base64);
                        string photoCmd = $"C:{DateTime.Now.Ticks + 1}:DATA UPDATE biophoto PIN={pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                        admsQueue.BroadcastCommand(photoCmd, excludeSn: null);
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [UserUpdate] Error pushing ADMS for PIN={pin}: {ex.Message}\n");
            }
        }

        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Single User Update: PIN={pin} Name={req.Name} Result={ok} ErrorCode={errCode} Msg={sdkMsg}\n");
        return Ok(new { success = ok, errorCode = errCode, sdkMessage = sdkMsg, message = ok ? $"Đã cập nhật user {pin}" : $"Cập nhật thất bại: {sdkMsg}" });
    }

    /// <summary>DELETE /api/users/{pin} — Xóa user khỏi thiết bị và DB</summary>
    [HttpDelete("{pin}")]
    public async Task<IActionResult> Delete(string pin)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        bool ok = _zk.DeleteUser(pin);

        var existing = await _db.Users.FirstOrDefaultAsync(u => u.Pin == pin);
        if (existing != null)
        {
            _db.Users.Remove(existing);
            await _db.SaveChangesAsync();
        }

        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Single User Delete: PIN={pin} Result={ok}\n");
        return Ok(new { success = ok, message = ok ? $"Đã xóa user {pin}" : "Xóa thất bại" });
    }

    /// <summary>DELETE /api/users/empty-pin — Xóa user bị lỗi (mã PIN rỗng)</summary>
    [HttpDelete("empty-pin")]
    public IActionResult DeleteEmptyPin()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        bool ok = _zk.DeleteUser("");
        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Single User Delete: PIN=(empty) Result={ok}\n");
        return Ok(new { success = ok, message = ok ? "Đã xóa user có mã PIN rỗng" : "Xóa thất bại" });
    }

    /// <summary>DELETE /api/users/clear — Xóa TOÀN BỘ user khỏi thiết bị và DB</summary>
    [HttpDelete("clear")]
    public async Task<IActionResult> ClearAll()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        bool ok = _zk.ClearAllUsers();
        if (ok)
        {
            var allUsers = await _db.Users.ToListAsync();
            _db.Users.RemoveRange(allUsers);
            await _db.SaveChangesAsync();
        }

        AppendLogToFile($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Clear All Users Result={ok}\n");
        return Ok(new { success = ok, message = ok ? "Đã xóa toàn bộ dữ liệu người dùng trên thiết bị và DB" : "Xóa toàn bộ thất bại" });
    }

    /// <summary>POST /api/users/restore-from-db — Khôi phục toàn bộ users từ Database xuống máy quét</summary>
    [HttpPost("restore-from-db")]
    public async Task<IActionResult> RestoreFromDb()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        var dbUsers = await _db.Users.ToListAsync();
        int successCount = 0;
        int failCount = 0;

        foreach (var u in dbUsers)
        {
            if (string.IsNullOrEmpty(u.Pin)) continue;
            
            var (ok, _, _) = _zk.SetUserWithResult(
                u.Pin, 
                u.Name ?? $"Hoc sinh {u.Pin}", 
                u.Password ?? "", 
                u.Privilege, 
                true, 
                u.CardNumber ?? "");
            
            if (ok) successCount++;
            else failCount++;
        }

        return Ok(new { 
            success = true, 
            message = $"Đã khôi phục thành công {successCount}/{dbUsers.Count} người dùng xuống máy quét.",
            failed = failCount
        });
    }

    /// <summary>POST /api/users/sync-batch — Upload nhiều user cùng lúc xuống ZKTeco & Cập nhật MySQL DB</summary>
    [HttpPost("sync-batch")]
    public async Task<IActionResult> SyncBatch([FromBody] List<CreateUserRequest> users, [FromServices] ADMSQueueService admsQueue)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị ZKTeco" });

        var sw = Stopwatch.StartNew();

        // Lấy thông tin phần cứng thiết bị
        string deviceModel = "SenseFace";
        string serialNumber = "UNKNOWN";
        string firmware = "N/A";

        try
        {
            var info = _zk.GetAllDevicesStatus().FirstOrDefault(d => d.connected && d.info != null)?.info;
            if (info != null)
            {
                if (!string.IsNullOrEmpty(info.Model)) deviceModel = info.Model;
                if (!string.IsNullOrEmpty(info.SerialNumber)) serialNumber = info.SerialNumber;
                if (!string.IsNullOrEmpty(info.FirmwareVersion)) firmware = info.FirmwareVersion;
            }
        }
        catch
        {
            // Bỏ qua nếu lỗi lấy device info
        }

        int successCount = 0;
        int failedCount = 0;
        var results = new List<object>();

        var logSb = new System.Text.StringBuilder();
        logSb.AppendLine($"\n======================================== Batch Sync Log [{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ========================================");
        logSb.AppendLine($"Device Model : {deviceModel} | Serial: {serialNumber} | Firmware: {firmware}");
        logSb.AppendLine($"Total Users  : {users.Count}");
        logSb.AppendLine($"--------------------------------------------------------------------------------------------------------");

        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction = null;

        try
        {
            var batchPayload = users.Select(u => (
                u.Pin,
                u.Name,
                u.Password ?? "",
                u.Privilege,
                u.Enabled,
                u.CardNumber ?? "",
                u.FacePhoto
            )).ToList();

            // Giao tiếp với thiết bị phần cứng (Rất chậm, mất từ vài giây đến vài chục giây)
            // PHẢI làm trước khi mở Database Transaction để tránh lỗi Timeout DB
            var batchResults = _zk.SetUsersBatchWithResult(batchPayload);

            // CHỈ mở transaction sau khi thiết bị đã trả kết quả
            transaction = await _db.Database.BeginTransactionAsync();

            var inputPins = batchResults.Select(r => r.Pin).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
            var inputIds = users.Select(u => u.Id).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            
            var existingUsersList = await _db.Users
                .Where(u => inputPins.Contains(u.Pin) || inputIds.Contains(u.Id))
                .ToListAsync();

            var existingById = existingUsersList
                .Where(u => !string.IsNullOrEmpty(u.Id))
                .GroupBy(u => u.Id)
                .ToDictionary(g => g.Key, g => g.First());

            var existingByPin = existingUsersList
                .GroupBy(u => u.Pin)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (var r in batchResults)
            {
                var req = users.FirstOrDefault(u => u.Pin == r.Pin);
                bool ok = r.Success;
                int errCode = r.ErrorCode;
                string sdkMsg = r.SdkMessage;

                if (!ok && errCode == 998 && sdkMsg != null && sdkMsg.Contains("Unverified on Device RAM"))
                {
                    ok = true;
                    sdkMsg = "SDK Failed (998) but ADMS will sync it.";
                }

                if (ok) successCount++;
                else failedCount++;

                var syncStatus = ok ? SyncStatus.Success : SyncStatus.Failed;
                var now = DateTime.UtcNow;

                logSb.AppendLine($"[{now:HH:mm:ss}] PIN={r.Pin} Name={r.Name} Status={(ok ? "SUCCESS" : "FAILED")} ErrorCode={errCode} SdkMsg={sdkMsg}");

                UserEntity existing = null;
                if (req != null && !string.IsNullOrEmpty(req.Id) && existingById.TryGetValue(req.Id, out var byId))
                    existing = byId;
                else if (existingByPin.TryGetValue(r.Pin, out var byPin))
                    existing = byPin;

                if (existing != null)
                {
                    existing.Pin = r.Pin;
                    existing.Name = r.Name;
                    if (req != null)
                    {
                        existing.Role = !string.IsNullOrEmpty(req.Role) ? req.Role : existing.Role;
                        existing.Mssv = req.Mssv ?? existing.Mssv;
                        existing.ClassName = req.ClassName ?? existing.ClassName;
                        existing.Dob = req.Dob ?? existing.Dob;
                        existing.Privilege = req.Privilege;
                        existing.Password = req.Password ?? "";
                        existing.CardNumber = req.CardNumber ?? "";
                        existing.Enabled = req.Enabled;
                        if (!string.IsNullOrEmpty(req.FacePhoto))
                            existing.FacePhoto = req.FacePhoto;
                    }
                    existing.Synced = ok;
                    existing.SyncStatus = syncStatus;
                    existing.SyncError = ok ? null : sdkMsg;
                    existing.LastSyncTime = now;
                    existing.DeviceId = serialNumber;
                    existing.UpdatedAt = now;
                    
                    existingByPin[r.Pin] = existing;
                }
                else
                {
                    var newUser = new UserEntity
                    {
                        Id = (req != null && !string.IsNullOrEmpty(req.Id)) ? req.Id : Guid.NewGuid().ToString("N"),
                        Pin = r.Pin,
                        Name = r.Name,
                        Role = (req != null && !string.IsNullOrEmpty(req.Role)) ? req.Role : "Student",
                        Mssv = req?.Mssv,
                        ClassName = req?.ClassName,
                        Dob = req?.Dob,
                        Privilege = req?.Privilege ?? 0,
                        Password = req?.Password ?? "",
                        CardNumber = req?.CardNumber ?? "",
                        Enabled = req?.Enabled ?? true,
                        FacePhoto = req?.FacePhoto,
                        Synced = ok,
                        SyncStatus = syncStatus,
                        SyncError = ok ? null : sdkMsg,
                        LastSyncTime = now,
                        DeviceId = serialNumber,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    _db.Users.Add(newUser);
                    if (!string.IsNullOrEmpty(newUser.Id)) existingById[newUser.Id] = newUser;
                    existingByPin[r.Pin] = newUser;
                }

                // 3.5 [QUAN TRỌNG] Đẩy lệnh nạp User và khuôn mặt qua ADMS cho tất cả user đã sync thành công (bao gồm 998)
                if (ok && req != null)
                {
                    try
                    {
                        var devices = _zk.GetAllDevicesStatus();
                        if (devices != null)
                        {
                            string safeName = (req.Name ?? "").Replace("Đ", "D").Replace("đ", "d").Normalize(System.Text.NormalizationForm.FormD);
                            safeName = new string(safeName.Where(c => c <= 127).ToArray());
                            
                            string userInfoCmd = $"C:{admsQueue.NextCommandId()}:DATA UPDATE userinfo PIN={r.Pin}\tName={safeName}\tPri={req.Privilege}\tPasswd={req.Password ?? ""}\tCard={req.CardNumber ?? ""}\tGrp=1\tTZ=0000000000000000\tVerify=0\tViceCard=\tExpires=0\tStartDatetime=0\tEndDatetime=0";
                            string photoCmd = null;
                            if (!string.IsNullOrEmpty(req.FacePhoto))
                            {
                                string base64 = req.FacePhoto.Contains(",") ? req.FacePhoto.Split(',')[1] : req.FacePhoto;
                                byte[] imageBytes = Convert.FromBase64String(base64);
                                photoCmd = $"C:{admsQueue.NextCommandId()}:DATA UPDATE biophoto PIN={r.Pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                            }

                            var targetSns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var d in devices)
                            {
                                if (d.connected && d.info != null && !string.IsNullOrEmpty(d.info.SerialNumber))
                                    targetSns.Add(d.info.SerialNumber);
                            }
                            foreach (var admsDev in admsQueue.GetActiveDevices())
                            {
                                if (!string.IsNullOrEmpty(admsDev.SN))
                                    targetSns.Add(admsDev.SN);
                            }

                            foreach (var sn in targetSns)
                            {
                                admsQueue.EnqueueCommand(sn, userInfoCmd);
                                logSb.AppendLine($"[{now:HH:mm:ss}] PIN={r.Pin} -> Đã đưa lệnh ADMS userinfo vào hàng đợi cho SN={sn}.");
                                if (photoCmd != null)
                                {
                                    admsQueue.EnqueueCommand(sn, photoCmd);
                                    logSb.AppendLine($"[{now:HH:mm:ss}] PIN={r.Pin} -> Đã đưa lệnh ADMS biophoto vào hàng đợi cho SN={sn}.");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logSb.AppendLine($"[{now:HH:mm:ss}] PIN={r.Pin} -> Lỗi tạo lệnh ADMS: {ex.Message}");
                    }
                }

                // 4. Thêm nhật ký đồng bộ vào `sync_history`
                _db.SyncHistories.Add(new SyncHistoryEntity
                {
                    Pin = r.Pin,
                    UserName = r.Name,
                    DeviceId = serialNumber,
                    Status = syncStatus,
                    ErrorCode = errCode,
                    SdkMessage = sdkMsg != null && sdkMsg.Length > 255 ? sdkMsg.Substring(0, 255) : sdkMsg,
                    CreatedAt = now
                });

                results.Add(new
                {
                    pin = r.Pin,
                    name = r.Name,
                    status = syncStatus.ToString(),
                    statusCode = (int)syncStatus,
                    errorCode = errCode,
                    sdkMessage = sdkMsg
                });
            }

            // Gộp SaveChangesAsync() sau batch để tối ưu hiệu năng
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            // Xóa cache để API GET /api/students cập nhật trạng thái mới nhất
            _cache.Remove("StudentsAll");
            _cache.Remove("StudentsSync");

            sw.Stop();

            logSb.AppendLine($"Result Summary: Total={users.Count}, Success={successCount}, Failed={failedCount}, Duration={sw.ElapsedMilliseconds}ms");
            logSb.AppendLine("========================================================================================================\n");
            AppendLogToFile(logSb.ToString());

            return Ok(new
            {
                success = true,
                total = users.Count,
                successCount = successCount,
                failedCount = failedCount,
                durationMs = sw.ElapsedMilliseconds,
                device = deviceModel,
                serialNumber = serialNumber,
                firmware = firmware,
                results = results
            });
        }
        catch (Exception ex)
        {
            if (transaction != null) await transaction.RollbackAsync();
            string innerMsg = ex.InnerException != null ? ex.InnerException.Message : "";
            string fullError = string.IsNullOrEmpty(innerMsg) ? ex.Message : $"{ex.Message} - Inner: {innerMsg}";
            logSb.AppendLine($"Batch Exception: {fullError}");
            AppendLogToFile(logSb.ToString());

            return StatusCode(500, new
            {
                success = false,
                message = $"Lỗi trong quá trình đồng bộ batch: {fullError}"
            });
        }
        finally
        {
            if (transaction != null) await transaction.DisposeAsync();
        }
    }

    /// <summary>
    /// POST /api/users/push-faces-to-device — Đẩy user info + ảnh khuôn mặt từ DB sang thiết bị cụ thể qua ADMS
    /// Body: { "serialNumber": "2145251301666", "onlyWithFace": true }
    /// Dùng để đồng bộ sang máy mới (VD: MB80SL) mà không cần đăng ký lại từ đầu
    /// </summary>
    [HttpPost("push-faces-to-device")]
    public async Task<IActionResult> PushFacesToDevice(
        [FromBody] PushFacesRequest req,
        [FromServices] ADMSQueueService admsQueue)
    {
        try
        {
            if (string.IsNullOrEmpty(req.SerialNumber))
                return BadRequest(new { success = false, message = "Thiếu serialNumber" });

            // Kiểm tra thiết bị đang kết nối ADMS không
            var allDevices = _zk.GetAllDevicesStatus();
            var targetDevice = allDevices.FirstOrDefault(d => 
                d.connected && d.info != null && d.info.SerialNumber == req.SerialNumber);

            if (targetDevice == null)
                return BadRequest(new { success = false, message = $"Thiết bị SN={req.SerialNumber} không tồn tại hoặc chưa kết nối ADMS" });

            // Lấy danh sách PIN trước (cực nhanh và nhẹ vì không load ảnh Base64)
            IQueryable<UserEntity> baseQuery = _db.Users;
            if (req.OnlyWithFace)
                baseQuery = baseQuery.Where(u => u.FacePhoto != null && u.FacePhoto != "");

            var allPins = await baseQuery.OrderBy(u => u.Pin).Select(u => u.Pin).ToListAsync();

            if (allPins.Count == 0)
                return Ok(new { success = true, message = "Không có user nào phù hợp để đẩy", pushed = 0 });

            string sn = req.SerialNumber;
            int pushedUser = 0;
            int pushedFace = 0;
            int skippedFace = 0;
            var errors = new List<string>();

            // Chạy từng batch (500 user/lần) bằng cách query theo danh sách PIN
            // Cách này giải quyết triệt để lỗi MySQL đọc nhầm hàng tấn cột FacePhoto của các dòng bị Skip
            int batchSize = 500;
            for (int i = 0; i < allPins.Count; i += batchSize)
            {
                var pinChunk = allPins.Skip(i).Take(batchSize).ToList();

                // Truy vấn lấy dữ liệu chi tiết (kể cả ảnh FacePhoto) cho đúng 500 user này
                var usersBatch = await _db.Users
                    .Where(u => pinChunk.Contains(u.Pin))
                    .Select(u => new {
                        u.Pin, u.Name, u.Privilege, u.Password, u.CardNumber, u.FacePhoto
                    })
                    .ToListAsync();

                foreach (var user in usersBatch)
                {
                    try
                    {
                        // 1. Đẩy thông tin user
                        string safeName = (user.Name ?? "").Replace("Đ", "D").Replace("đ", "d")
                            .Normalize(System.Text.NormalizationForm.FormD);
                        safeName = new string(safeName.Where(c => c <= 127).ToArray());
                        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"User_{user.Pin}";

                        string userInfoCmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE userinfo PIN={user.Pin}\tName={safeName}" +
                            $"\tPri={user.Privilege}\tPasswd={user.Password ?? ""}\tCard={user.CardNumber ?? ""}" +
                            $"\tGrp=1\tTZ=0000000000000000\tVerify=0\tViceCard=\tExpires=0\tStartDatetime=0\tEndDatetime=0";
                        admsQueue.EnqueueCommand(sn, userInfoCmd);
                        pushedUser++;

                        // 2. Đẩy ảnh khuôn mặt (nếu có)
                        if (!string.IsNullOrEmpty(user.FacePhoto))
                        {
                            try
                            {
                                string base64 = user.FacePhoto.Contains(",")
                                    ? user.FacePhoto.Split(',')[1]
                                    : user.FacePhoto;
                                byte[] imageBytes = Convert.FromBase64String(base64);

                                // Type=9: JPG photo — máy tự enroll khuôn mặt theo thuật toán riêng
                                string photoCmd = $"C:{DateTime.Now.Ticks + 1}:DATA UPDATE biophoto PIN={user.Pin}" +
                                    $"\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                                admsQueue.EnqueueCommand(sn, photoCmd);
                                pushedFace++;
                            }
                            catch (Exception ex)
                            {
                                skippedFace++;
                                errors.Add($"PIN={user.Pin}: lỗi ảnh — {ex.Message}");
                            }
                        }
                        else
                        {
                            skippedFace++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"PIN={user.Pin}: {ex.Message}");
                    }
                }
            }
            return Ok(new
            {
                success = true,
                message = $"Đã đưa vào hàng đợi ADMS: {pushedUser} user, {pushedFace} khuôn mặt cho thiết bị SN={sn}. Máy sẽ xử lý dần trong vài phút.",
                targetDevice = new { sn, ip = targetDevice.ip, model = targetDevice.info?.Model },
                pushedUser,
                pushedFace,
                skippedFace,
                totalUsers = allPins.Count,
                errors = errors.Take(20) // Chỉ trả tối đa 20 lỗi để tránh response quá dài
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message, stack = ex.StackTrace });
        }
    }

    /// <summary>GET /api/users/sync-history — Lấy lịch sử đồng bộ</summary>
    [HttpGet("sync-history")]
    public async Task<IActionResult> GetSyncHistory([FromQuery] int limit = 100)
    {
        try
        {
            var history = await _db.SyncHistories
                .OrderByDescending(h => h.CreatedAt)
                .Take(limit)
                .Select(h => new
                {
                    id = h.Id,
                    pin = h.Pin,
                    userName = h.UserName,
                    deviceId = h.DeviceId,
                    status = h.Status.ToString(),
                    statusCode = (int)h.Status,
                    errorCode = h.ErrorCode,
                    sdkMessage = h.SdkMessage,
                    createdAt = h.CreatedAt
                })
                .ToListAsync();

            return Ok(new { success = true, count = history.Count, data = history });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/users/logs — Xem file log đồng bộ</summary>
    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs([FromQuery] bool download = false)
    {
        var logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");

        // Nếu file chưa tồn tại trên ổ đĩa, tạo tự động từ bảng sync_history trong DB
        if (!System.IO.File.Exists(logPath))
        {
            try
            {
                var historyLogs = await _db.SyncHistories
                    .OrderByDescending(h => h.CreatedAt)
                    .Take(100)
                    .ToListAsync();

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"======================================== API Sync Requests Log ========================================");
                sb.AppendLine($"Generated At: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"Source      : MySQL Database (`sync_history` table)");
                sb.AppendLine($"--------------------------------------------------------------------------------------------------------");

                if (historyLogs.Count == 0)
                {
                    sb.AppendLine("Chưa có lượt đồng bộ nào được ghi nhận trong hệ thống.");
                }
                else
                {
                    foreach (var h in historyLogs)
                    {
                        sb.AppendLine($"[{h.CreatedAt:yyyy-MM-dd HH:mm:ss}] PIN={h.Pin} Name={h.UserName} Device={h.DeviceId} Status={h.Status} ErrorCode={h.ErrorCode} SdkMsg={h.SdkMessage}");
                    }
                }
                sb.AppendLine($"================================================================================================--------\n");

                string generatedContent = sb.ToString();
                AppendLogToFile(generatedContent);

                if (download)
                    return File(System.Text.Encoding.UTF8.GetBytes(generatedContent), "text/plain", "api_requests.log");
                else
                    return Content(generatedContent, "text/plain", System.Text.Encoding.UTF8);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = $"Chưa có file log và lỗi đọc DB: {ex.Message}" });
            }
        }

        if (download)
        {
            var fileBytes = System.IO.File.ReadAllBytes(logPath);
            return File(fileBytes, "text/plain", "api_requests.log");
        }
        else
        {
            var content = System.IO.File.ReadAllText(logPath);
            return Content(content, "text/plain", System.Text.Encoding.UTF8);
        }
    }

    [HttpGet("test-photo")]
    public IActionResult TestPhoto()
    {
        return Ok(new { success = false, message = "Test endpoint disabled for multi-device manager" });
    }
}

public class CreateUserRequest
{
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public int Privilege { get; set; } = 0;
    public bool Enabled { get; set; } = true;
    public string? Password { get; set; }
    public string? CardNumber { get; set; }
    public string? Role { get; set; }
    public string? Mssv { get; set; }
    public string? ClassName { get; set; }
    public string? Dob { get; set; }
    public string? FacePhoto { get; set; }
    public string? Id { get; set; }
}

public class PushFacesRequest
{
    /// <summary>Serial Number của thiết bị đích (lấy từ /api/device/all-status)</summary>
    public string SerialNumber { get; set; } = "";
    /// <summary>Nếu true: chỉ đẩy user có ảnh khuôn mặt. Nếu false: đẩy tất cả user kể cả không có ảnh</summary>
    public bool OnlyWithFace { get; set; } = true;
}
