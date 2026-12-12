// =====================================================
// Controllers/StudentsController.cs
// CRUD người dùng với MySQL — Source of Truth
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;
using ZKFaceAPI.Services;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class StudentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private const string CacheKey = "StudentsAll";

    public StudentsController(AppDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    // -------------------------------------------------------
    // GET /api/students — Lấy tất cả người dùng từ DB (cached 60s)
    // -------------------------------------------------------
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        try
        {
            if (_cache.TryGetValue(CacheKey, out var cached))
                return Ok(new { success = true, count = (cached as System.Collections.IList)?.Count ?? 0, data = cached });

            var users = await _db.Users
                .Where(u => !u.Pin.StartsWith("1701"))
                .OrderBy(u => u.CreatedAt)
                .Select(u => new
                {
                    id = u.Id,
                    pin = u.Pin,
                    name = u.Name,
                    role = u.Role ?? "Student",
                    mssv = u.Mssv ?? "",
                    className = u.ClassName ?? "",
                    dob = u.Dob ?? "",
                    privilege = u.Privilege,
                    password = u.Password,
                    cardNumber = u.CardNumber,
                    enabled = u.Enabled,
                    // Dùng cột HasFace đã được tính sẵn, TUYỆT ĐỐI không tham chiếu FacePhoto
                    // vì EF Core sẽ load toàn bộ cột ảnh (base64 MB) của 3000+ user vào RAM!
                    hasFace = u.HasFace,
                    // KHÔNG TRẢ VỀ facePhoto (Base64) ĐỂ TRÁNH QUÁ TẢI BĂNG THÔNG
                    synced = u.Synced,
                    syncStatus = u.SyncStatus.ToString(),
                    syncStatusCode = (int)u.SyncStatus,
                    syncError = u.SyncError,
                    lastSyncTime = u.LastSyncTime,
                    deviceId = u.DeviceId,
                    createdAt = u.CreatedAt,
                    updatedAt = u.UpdatedAt
                })
                .ToListAsync();

            _cache.Set(CacheKey, users, TimeSpan.FromSeconds(60));
            return Ok(new { success = true, count = users.Count, data = users });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // GET /api/students/sync — Chỉ trả pin+mssv+name cho Flutter App sync
    // Nhẹ hơn 90% so với /api/students đầy đủ
    // -------------------------------------------------------
    [HttpGet("sync")]
    public async Task<IActionResult> GetSync()
    {
        const string syncKey = "StudentsSync";
        try
        {
            if (_cache.TryGetValue(syncKey, out var cached))
                return Ok(new { success = true, data = cached });

            var users = await _db.Users
                .Where(u => !u.Pin.StartsWith("1701"))
                .Select(u => new { pin = u.Pin, mssv = u.Mssv ?? "", name = u.Name })
                .ToListAsync();

            _cache.Set(syncKey, users, TimeSpan.FromSeconds(60));
            return Ok(new { success = true, data = users });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students — Thêm mới hoặc cập nhật (upsert by PIN)
    // -------------------------------------------------------
    [HttpPost]
    public async Task<IActionResult> Upsert([FromBody] StudentRequest req)
    {
        try
        {
            UserEntity? existing = null;

            if (!string.IsNullOrEmpty(req.Id))
                existing = await _db.Users.FindAsync(req.Id);

            if (existing == null && !string.IsNullOrEmpty(req.Pin))
                existing = await _db.Users.FirstOrDefaultAsync(u => u.Pin == req.Pin);

            var statusEnum = req.SyncStatus.HasValue ? (SyncStatus)req.SyncStatus.Value : (req.Synced ? SyncStatus.Success : SyncStatus.Pending);

            if (existing != null)
            {
                existing.Pin        = req.Pin;
                existing.Name       = req.Name;
                existing.Role       = !string.IsNullOrEmpty(req.Role) ? req.Role : existing.Role;
                existing.Mssv       = req.Mssv;
                existing.ClassName  = req.ClassName;
                existing.Dob        = req.Dob;
                existing.Privilege  = req.Privilege;
                existing.Password   = req.Password ?? "";
                existing.CardNumber = req.CardNumber ?? "";
                existing.Enabled    = req.Enabled;
                existing.Synced     = req.Synced;
                existing.SyncStatus = statusEnum;
                existing.UpdatedAt  = DateTime.UtcNow;

                if (!string.IsNullOrEmpty(req.FacePhoto))
                    existing.FacePhoto = req.FacePhoto;

                // KHÔNG GỌI _db.Users.Update(existing) VÌ THỰC THỂ ĐÃ ĐƯỢC THEO DÕI (TRACKED).
                // Việc gọi Update() sẽ ép EF cập nhật tất cả các cột. Nếu không có cột nào đổi giá trị,
                // MySQL trả về 0 row affected -> EF Core tưởng là lỗi Concurrency.
                await _db.SaveChangesAsync();
                
                // Xóa cache để API load lại danh sách mới
                _cache.Remove("StudentsAll");
                _cache.Remove("StudentsSync");
                
                return Ok(new { success = true, message = "Đã cập nhật người dùng", id = existing.Id });
            }
            else
            {
                var user = new UserEntity
                {
                    Id          = !string.IsNullOrEmpty(req.Id) ? req.Id : Guid.NewGuid().ToString("N"),
                    Pin         = req.Pin,
                    Name        = req.Name,
                    Role        = !string.IsNullOrEmpty(req.Role) ? req.Role : "Student",
                    Mssv        = req.Mssv,
                    ClassName   = req.ClassName,
                    Dob         = req.Dob,
                    Privilege   = req.Privilege,
                    Password    = req.Password ?? "",
                    CardNumber  = req.CardNumber ?? "",
                    Enabled     = req.Enabled,
                    FacePhoto   = req.FacePhoto,
                    Synced      = req.Synced,
                    SyncStatus  = statusEnum,
                    CreatedAt   = DateTime.UtcNow,
                    UpdatedAt   = DateTime.UtcNow
                };

                _db.Users.Add(user);
                await _db.SaveChangesAsync();

                _cache.Remove("StudentsAll");
                _cache.Remove("StudentsSync");

                return Ok(new { success = true, message = "Đã thêm người dùng mới", id = user.Id });
            }
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students/batch — Lưu nhiều người dùng vào DB (Tối ưu High Performance)
    // -------------------------------------------------------
    [HttpPost("batch")]
    public async Task<IActionResult> SaveBatch([FromBody] List<StudentRequest> users)
    {
        try
        {
            if (users == null || users.Count == 0)
                return Ok(new { success = true, message = "Không có dữ liệu để lưu" });

            int saved = 0, updated = 0;

            // Nạp toàn bộ PIN và ID cần kiểm tra bằng 1 truy vấn SQL duy nhất (GroupBy để tránh crash nếu CSDL có PIN trùng)
            var inputPins = users.Select(u => u.Pin).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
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

            // Lấy danh sách PIN cán bộ để không nhận nhầm vào bảng sinh viên
            var empPins = await _db.Employees.Select(e => e.Pin).ToListAsync();
            var empPinSet = new HashSet<string>(empPins);

            foreach (var req in users)
            {
                if (string.IsNullOrEmpty(req.Pin)) continue;
                // Bỏ qua cán bộ nếu không phải sinh viên có MSSV
                if (empPinSet.Contains(req.Pin) && string.IsNullOrEmpty(req.Mssv)) continue;

                var statusEnum = req.SyncStatus.HasValue 
                    ? (SyncStatus)req.SyncStatus.Value 
                    : (req.Synced ? SyncStatus.Success : SyncStatus.Pending);

                UserEntity existing = null;
                if (!string.IsNullOrEmpty(req.Id) && existingById.TryGetValue(req.Id, out var byId))
                    existing = byId;
                else if (existingByPin.TryGetValue(req.Pin, out var byPin))
                    existing = byPin;

                if (existing != null)
                {
                    existing.Pin        = req.Pin;
                    existing.Name       = req.Name;
                    existing.Role       = !string.IsNullOrEmpty(req.Role) ? req.Role : existing.Role;
                    existing.Mssv       = req.Mssv;
                    existing.ClassName  = req.ClassName;
                    existing.Dob        = req.Dob;
                    existing.Privilege  = req.Privilege;
                    existing.Password   = req.Password ?? "";
                    existing.CardNumber = req.CardNumber ?? "";
                    existing.Enabled    = req.Enabled;
                    existing.Synced     = req.Synced;
                    existing.SyncStatus = statusEnum;
                    existing.UpdatedAt  = DateTime.UtcNow;
                    if (!string.IsNullOrEmpty(req.FacePhoto))
                        existing.FacePhoto = req.FacePhoto;
                        
                    existingByPin[req.Pin] = existing;
                    updated++;
                }
                else
                {
                    var newUser = new UserEntity
                    {
                        Id          = !string.IsNullOrEmpty(req.Id) ? req.Id : Guid.NewGuid().ToString("N"),
                        Pin         = req.Pin,
                        Name        = req.Name,
                        Role        = !string.IsNullOrEmpty(req.Role) ? req.Role : "Student",
                        Mssv        = req.Mssv,
                        ClassName   = req.ClassName,
                        Dob         = req.Dob,
                        Privilege   = req.Privilege,
                        Password    = req.Password ?? "",
                        CardNumber  = req.CardNumber ?? "",
                        Enabled     = req.Enabled,
                        FacePhoto   = req.FacePhoto,
                        Synced      = req.Synced,
                        SyncStatus  = statusEnum,
                        CreatedAt   = DateTime.UtcNow,
                        UpdatedAt   = DateTime.UtcNow
                    };
                    _db.Users.Add(newUser);
                    if (!string.IsNullOrEmpty(newUser.Id)) existingById[newUser.Id] = newUser;
                    existingByPin[req.Pin] = newUser; 
                    saved++;
                }
            }

            await _db.SaveChangesAsync();
            
            _cache.Remove("StudentsAll");
            _cache.Remove("StudentsSync");

            return Ok(new { success = true, message = $"Đã lưu {saved} mới, cập nhật {updated} vào CSDL" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students/batch-update — Cập nhật hàng loạt từ Excel (Chỉ update Tên, MSSV, Lớp, Ngày sinh)
    // -------------------------------------------------------
    [HttpPost("batch-update")]
    public async Task<IActionResult> BatchUpdate([FromBody] List<StudentRequest> users)
    {
        try
        {
            if (users == null || users.Count == 0)
                return Ok(new { success = true, message = "Không có dữ liệu để cập nhật" });

            int updated = 0;
            int notFound = 0;

            var inputPins = users.Select(u => u.Pin).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
            
            var existingUsersList = await _db.Users
                .Where(u => inputPins.Contains(u.Pin))
                .ToListAsync();

            var existingByPin = existingUsersList
                .GroupBy(u => u.Pin)
                .ToDictionary(g => g.Key, g => g.First());

            // Lấy danh sách PIN cán bộ để không nhận nhầm vào bảng sinh viên
            var empPins = await _db.Employees.Select(e => e.Pin).ToListAsync();
            var empPinSet = new HashSet<string>(empPins);

            foreach (var req in users)
            {
                if (string.IsNullOrEmpty(req.Pin)) continue;
                // Bỏ qua cán bộ nếu không phải sinh viên có MSSV
                if (empPinSet.Contains(req.Pin) && string.IsNullOrEmpty(req.Mssv)) continue;

                if (existingByPin.TryGetValue(req.Pin, out var existing))
                {
                    existing.Name       = !string.IsNullOrEmpty(req.Name) ? req.Name : existing.Name;
                    existing.Mssv       = req.Mssv;
                    existing.ClassName  = req.ClassName;
                    existing.Dob        = req.Dob;
                    existing.Synced     = false; // Yêu cầu đồng bộ lại
                    existing.SyncStatus = SyncStatus.Pending;
                    existing.UpdatedAt  = DateTime.UtcNow;
                    
                    updated++;
                }
                else
                {
                    notFound++;
                }
            }

            await _db.SaveChangesAsync();
            
            _cache.Remove("StudentsAll");
            _cache.Remove("StudentsSync");

            return Ok(new { success = true, message = $"Đã cập nhật {updated} người dùng. Bỏ qua {notFound} mã PIN không tồn tại." });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // DELETE /api/students/{id} — Xóa theo id nội bộ
    // -------------------------------------------------------
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        try
        {
            string cleanPin = id.Replace("u_dev_", "");
            if (cleanPin.StartsWith("u_"))
            {
                var parts = cleanPin.Split('_');
                cleanPin = parts[parts.Length - 1];
            }

            var user = await _db.Users.FindAsync(id) 
                    ?? await _db.Users.FirstOrDefaultAsync(u => u.Pin == id || u.Pin == cleanPin);
            
            if (user == null)
            {
                return Ok(new { success = true, message = "Người dùng không có trong DB hoặc đã được xóa" });
            }

            _db.Users.Remove(user);
            await _db.SaveChangesAsync();

            _cache.Remove("StudentsAll");
            _cache.Remove("StudentsSync");

            return Ok(new { success = true, message = $"Đã xóa: {user.Name}" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // PUT /api/students/{id}/photo — Cập nhật ảnh khuôn mặt
    // -------------------------------------------------------
    [HttpPut("{id}/photo")]
    public async Task<IActionResult> UpdatePhoto(string id, [FromBody] PhotoRequest req)
    {
        try
        {
            var user = await _db.Users.FindAsync(id)
                    ?? await _db.Users.FirstOrDefaultAsync(u => u.Pin == id);

            if (user == null)
                return NotFound(new { success = false, message = "Không tìm thấy người dùng" });

            user.FacePhoto  = req.FacePhoto;
            user.Synced     = false;
            user.SyncStatus = SyncStatus.Pending; // Cần đồng bộ lại với máy
            user.UpdatedAt  = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            _cache.Remove("StudentsAll");
            _cache.Remove("StudentsSync");

            return Ok(new { success = true, message = "Đã cập nhật ảnh khuôn mặt" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students/face - Cập nhật ảnh khuôn mặt từ WebApp
    // -------------------------------------------------------
    [HttpPost("face")]
    public async Task<IActionResult> UpdateFacePhotoPost(
        [FromBody] PhotoRequest req,
        [FromServices] ZKService zk,
        [FromServices] ADMSQueueService admsQueue)
    {
        try
        {
            if (string.IsNullOrEmpty(req.Pin))
                return BadRequest(new { success = false, message = "Thiếu mã PIN" });

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Pin == req.Pin);
            if (user == null)
                return NotFound(new { success = false, message = "Không tìm thấy người dùng" });

            user.FacePhoto  = req.FacePhoto;
            user.Synced     = false; // Giữ nguyên Pending để SyncBatch có thể check
            user.SyncStatus = SyncStatus.Pending; 
            user.UpdatedAt  = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            // Nếu thiết bị đang kết nối, lấy tất cả Serial Number và đẩy lệnh ADMS
            string message = "Đã cập nhật ảnh khuôn mặt vào MySQL.";
            if (zk.IsConnected)
            {
                try
                {
                    string base64 = req.FacePhoto.Contains(",") ? req.FacePhoto.Split(',')[1] : req.FacePhoto;
                    byte[] imageBytes = Convert.FromBase64String(base64);
                    string command = $"C:1:DATA UPDATE biophoto PIN={req.Pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                    
                    var devices = zk.GetAllDevicesStatus();
                    if (devices != null)
                    {
                        foreach (var d in devices)
                        {
                            if (d.connected && d.info != null && !string.IsNullOrEmpty(d.info.SerialNumber))
                            {
                                string serial = d.info.SerialNumber;
                                admsQueue.EnqueueCommand(serial, command);
                                message += $" Đã đẩy xuống {serial}.";
                            }
                        }
                    }

                    // Đánh dấu là đã đồng bộ xong ảnh
                    user.Synced = true;
                    user.SyncStatus = SyncStatus.Success;
                    await _db.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    message += $" (Lỗi đẩy ADMS: {ex.Message})";
                }
            }

            return Ok(new { success = true, message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students/batch-face - Cập nhật hàng loạt ảnh khuôn mặt từ WebApp
    // -------------------------------------------------------
    [HttpPost("batch-face")]
    public async Task<IActionResult> UpdateBatchFacePhotoPost(
        [FromBody] List<PhotoRequest> requests,
        [FromServices] ZKService zk,
        [FromServices] ADMSQueueService admsQueue)
    {
        try
        {
            if (requests == null || requests.Count == 0)
                return BadRequest(new { success = false, message = "Danh sách ảnh trống" });

            int successCount = 0;
            int failCount = 0;
            string? deviceSerial = null;

            if (zk.IsConnected)
            {
                var info = zk.GetDeviceInfo();
                deviceSerial = info.SerialNumber;
            }

            foreach (var req in requests)
            {
                if (string.IsNullOrEmpty(req.Pin) || string.IsNullOrEmpty(req.FacePhoto))
                {
                    failCount++;
                    continue;
                }

                var user = await _db.Users.FirstOrDefaultAsync(u => u.Pin == req.Pin);
                if (user == null)
                {
                    failCount++;
                    continue;
                }

                user.FacePhoto = req.FacePhoto;
                user.Synced = false;
                user.SyncStatus = SyncStatus.Pending;
                user.UpdatedAt = DateTime.UtcNow;

                // Nếu thiết bị kết nối, đẩy lệnh ADMS xuống tất cả máy
                try
                {
                    string base64 = req.FacePhoto.Contains(",") ? req.FacePhoto.Split(',')[1] : req.FacePhoto;
                    byte[] imageBytes = Convert.FromBase64String(base64);

                    string command = $"C:1:DATA UPDATE biophoto PIN={req.Pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                    
                    var devices = zk.GetAllDevicesStatus();
                    if (devices != null)
                    {
                        foreach (var d in devices)
                        {
                            if (d.connected && d.info != null && !string.IsNullOrEmpty(d.info.SerialNumber))
                            {
                                string serial = d.info.SerialNumber;
                                admsQueue.EnqueueCommand(serial, command);
                            }
                        }
                    }

                    user.Synced = true;
                    user.SyncStatus = SyncStatus.Success;
                }
                catch
                {
                    // Lỗi đẩy ảnh thì vẫn để Pending để đẩy lại sau
                }

                successCount++;

            }

            await _db.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = $"Đã xử lý {requests.Count} ảnh. Thành công: {successCount}, Lỗi/Không tìm thấy User: {failCount}.",
                successCount,
                failCount
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    // -------------------------------------------------------
    // POST /api/students/import-from-device — Tải toàn bộ user từ máy chấm công về lưu vào MySQL DB
    // -------------------------------------------------------
    [HttpPost("import-from-device")]
    public async Task<IActionResult> ImportFromDevice([FromServices] ZKService zk)
    {
        if (!zk.IsConnected)
        {
            return BadRequest(new { success = false, message = "Chưa kết nối máy ZKTeco" });
        }

        try
        {
            var info = zk.GetDeviceInfo();
            string serialNumber = info.SerialNumber;

            var deviceUsers = zk.GetAllUsers();
            int imported = 0, updated = 0;
            var now = DateTime.UtcNow;

            // Danh sách mã PIN cán bộ trong bảng employees để TUYỆT ĐỐI KHÔNG kéo cán bộ vào bảng sinh viên
            var empPins = await _db.Employees.Select(e => e.Pin).ToListAsync();
            var empPinSet = new HashSet<string>(empPins);

            foreach (var u in deviceUsers)
            {
                // Nếu mã PIN này thuộc danh sách Cán bộ và không phải sinh viên -> BỎ QUA NGAY
                if (empPinSet.Contains(u.Pin))
                {
                    var isRealStudent = await _db.Users.AnyAsync(x => x.Pin == u.Pin && !string.IsNullOrEmpty(x.Mssv));
                    if (!isRealStudent) continue;
                }

                var existing = await _db.Users.FirstOrDefaultAsync(x => x.Pin == u.Pin);
                if (existing != null)
                {
                    existing.Name = u.Name;
                    existing.Password = u.Password ?? "";
                    existing.CardNumber = u.CardNumber ?? "";
                    existing.Privilege = u.Privilege;
                    existing.Enabled = u.Enabled;
                    existing.Synced = true;
                    existing.SyncStatus = SyncStatus.Success;
                    existing.DeviceId = serialNumber;
                    existing.LastSyncTime = now;
                    existing.UpdatedAt = now;
                    updated++;
                }
                else
                {
                    _db.Users.Add(new UserEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Pin = u.Pin,
                        Name = u.Name,
                        Role = "Student",
                        Password = u.Password ?? "",
                        CardNumber = u.CardNumber ?? "",
                        Privilege = u.Privilege,
                        Enabled = u.Enabled,
                        Synced = true,
                        SyncStatus = SyncStatus.Success,
                        DeviceId = serialNumber,
                        LastSyncTime = now,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                    imported++;
                }
            }

            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = $"Đã sao lưu từ thiết bị về CSDL MySQL: {imported} người dùng mới, {updated} cập nhật.", total = deviceUsers.Count });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }
}

// -------------------------------------------------------
// Request DTOs
// -------------------------------------------------------
public class StudentRequest
{
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Id { get; set; }
    public string? Role { get; set; }
    public string? Mssv { get; set; }
    public string? ClassName { get; set; }
    public string? Dob { get; set; }
    public int Privilege { get; set; } = 0;
    public bool Enabled { get; set; } = true;
    public bool Synced { get; set; } = false;
    public int? SyncStatus { get; set; }
    public string? Password { get; set; }
    public string? CardNumber { get; set; }
    public string? FacePhoto { get; set; }
}

public class PhotoRequest
{
    public string? Pin { get; set; }
    public string FacePhoto { get; set; } = "";
}
