// =====================================================
// Controllers/EmployeesController.cs — Quản lý danh sách Cán bộ / Giảng viên
// Tách biệt hoàn toàn với bảng `users` (sinh viên)
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;
using ZKFaceAPI.Services;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmployeesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ZKService _zk;
    private readonly ADMSQueueService _admsQueue;
    private readonly ILogger<EmployeesController> _logger;

    public EmployeesController(
        AppDbContext db,
        ZKService zk,
        ADMSQueueService admsQueue,
        ILogger<EmployeesController> logger)
    {
        _db = db;
        _zk = zk;
        _admsQueue = admsQueue;
        _logger = logger;
    }

    /// <summary>GET /api/employees — Lấy danh sách nhân viên / giảng viên</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? department, [FromQuery] string? search)
    {
        try
        {
            var query = _db.Employees.AsQueryable();

            if (!string.IsNullOrWhiteSpace(department) && department != "all")
            {
                query = query.Where(e => e.Department == department);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                query = query.Where(e => e.Name.Contains(s) || e.Pin.Contains(s) || e.Id.ToString().Contains(s));
            }

            var list = await query
                .OrderBy(e => e.Id)
                .ToListAsync();

            return Ok(new { success = true, count = list.Count, data = list });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi lấy danh sách nhân viên");
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/employees/departments — Danh sách phòng ban</summary>
    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments()
    {
        try
        {
            var depts = await _db.Employees
                .Select(e => e.Department)
                .Distinct()
                .OrderBy(d => d)
                .ToListAsync();

            return Ok(new { success = true, data = depts });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>POST /api/employees — Thêm mới cán bộ / giảng viên</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] EmployeeCreateDto req)
    {
        try
        {
            var pin = string.IsNullOrWhiteSpace(req.Pin) ? "" : req.Pin.Trim();

            var emp = new EmployeeEntity
            {
                Pin = pin,
                Name = req.Name.Trim(),
                Department = string.IsNullOrWhiteSpace(req.Department) ? "Chung" : req.Department.Trim(),
                Title = req.Title?.Trim(),
                ScheduleType = string.IsNullOrWhiteSpace(req.ScheduleType) ? "Standard" : req.ScheduleType.Trim(),
                Enabled = req.Enabled,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };

            _db.Employees.Add(emp);
            await _db.SaveChangesAsync();

            return Ok(new { success = true, message = "Đã thêm nhân viên thành công", data = emp });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>PUT /api/employees/{id} — Cập nhật cán bộ / giảng viên</summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] EmployeeCreateDto req)
    {
        try
        {
            var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == id);
            if (emp == null) return NotFound(new { success = false, message = "Không tìm thấy nhân viên" });

            emp.Pin = string.IsNullOrWhiteSpace(req.Pin) ? emp.Pin : req.Pin.Trim();
            emp.Name = req.Name.Trim();
            emp.Department = string.IsNullOrWhiteSpace(req.Department) ? emp.Department : req.Department.Trim();
            emp.Title = req.Title?.Trim();
            emp.ScheduleType = string.IsNullOrWhiteSpace(req.ScheduleType) ? emp.ScheduleType : req.ScheduleType.Trim();
            emp.Enabled = req.Enabled;
            emp.UpdatedAt = DateTime.Now;

            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = "Đã cập nhật nhân viên thành công", data = emp });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>DELETE /api/employees/{id} — Xóa nhân viên</summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == id);
            if (emp == null) return NotFound(new { success = false, message = "Không tìm thấy nhân viên" });

            _db.Employees.Remove(emp);
            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = "Đã xóa nhân viên thành công" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>
    /// POST /api/employees/sync-devices — Đồng bộ toàn bộ Cán bộ / Giảng viên xuống thiết bị ZKTeco
    /// Đẩy đồng thời qua Standalone SDK (TCP 4370) và giao thức ADMS Push
    /// </summary>
    [HttpPost("sync-devices")]
    public async Task<IActionResult> SyncToDevices()
    {
        try
        {
            var employees = await _db.Employees
                .Where(e => e.Enabled)
                .OrderBy(e => e.Id)
                .ToListAsync();

            // Bỏ qua cán bộ dùng chung PIN với bảng sinh viên (đã có sẵn khuôn mặt trên máy)
            // để không ghi đè tên / dữ liệu của user đó trên máy chấm công
            var empPins = employees.Select(e => e.Pin).ToList();
            var studentPins = await _db.Users
                .Where(u => empPins.Contains(u.Pin))
                .Select(u => u.Pin)
                .ToListAsync();
            var sharedSet = new HashSet<string>(studentPins);
            employees = employees.Where(e => !sharedSet.Contains(e.Pin)).ToList();

            if (employees.Count == 0)
            {
                return Ok(new { success = true, count = 0, message = "Không có nhân viên nào đang hoạt động để đồng bộ." });
            }

            int sdkSuccess = 0;
            int sdkFailed = 0;
            bool sdkConnected = _zk.IsConnected;

            // 1. Đồng bộ qua Standalone SDK (nếu đang kết nối TCP)
            if (sdkConnected)
            {
                try
                {
                    var batchPayload = employees.Select(e => (
                        Pin: e.Pin,
                        Name: RemoveDiacritics(e.Name),
                        Password: "",
                        Privilege: 0,
                        Enabled: e.Enabled,
                        CardNumber: "",
                        FacePhoto: ""
                    )).ToList();

                    var sdkResults = _zk.SetUsersBatchWithResult(batchPayload);
                    sdkSuccess = sdkResults.Count(r => r.Success || r.ErrorCode == 998);
                    sdkFailed = sdkResults.Count - sdkSuccess;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Lỗi khi đồng bộ nhân viên qua SDK");
                }
            }

            // 2. Đồng bộ qua giao thức ADMS Push (Broadcast cho toàn bộ máy chấm công online)
            int admsCmdCount = 0;
            var activeDevices = _admsQueue.GetActiveDevices();
            var allStatus = _zk.GetAllDevicesStatus();

            foreach (var emp in employees)
            {
                string safeName = RemoveDiacritics(emp.Name);
                string userInfoCmd = $"C:{DateTime.Now.Ticks}:DATA UPDATE userinfo PIN={emp.Pin}\tName={safeName}\tPri=0\tPasswd=\tCard=\tGrp=1\tTZ=0000000000000000\tVerify=0\tViceCard=\tExpires=0\tStartDatetime=0\tEndDatetime=0";

                // Enqueue vào từng thiết bị đang online qua ADMS
                _admsQueue.BroadcastCommand(userInfoCmd);
                admsCmdCount++;
            }

            return Ok(new
            {
                success = true,
                total = employees.Count,
                sdkConnected = sdkConnected,
                sdkSuccess = sdkSuccess,
                sdkFailed = sdkFailed,
                admsActiveDevices = activeDevices.Count,
                message = $"Đã phát lệnh đồng bộ {employees.Count} cán bộ / GV xuống máy quét ZKTeco thành công!"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi đồng bộ nhân viên xuống máy chấm công");
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>
    /// Loại bỏ dấu tiếng Việt để tương thích tốt nhất với màn hình và bộ nhớ thiết bị ZKTeco
    /// </summary>
    private static string RemoveDiacritics(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string normalized = text.Replace("Đ", "D").Replace("đ", "d").Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var c in normalized)
        {
            var uc = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (uc != System.Globalization.UnicodeCategory.NonSpacingMark && c <= 127)
            {
                sb.Append(c);
            }
        }
        return sb.ToString().Trim();
    }
}

public class EmployeeCreateDto
{
    public string Pin { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Department { get; set; }
    public string? Title { get; set; }
    public string? ScheduleType { get; set; } = "Standard";
    public bool Enabled { get; set; } = true;
}
