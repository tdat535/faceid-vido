// =====================================================
// FaceController.cs - Upload/Download ảnh khuôn mặt
// =====================================================

using Microsoft.AspNetCore.Mvc;
using ZKFaceAPI.Services;
using ZKFaceAPI.Models;
using ZKFaceAPI.Data;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class FaceController : ControllerBase
{
    private readonly ZKService _zk;
    public FaceController(ZKService zk) => _zk = zk;

    /// <summary>
    /// POST /api/face/upload
    /// Upload ảnh khuôn mặt (base64) lên thiết bị cho user theo PIN
    /// Body: { "pin": "00001", "faceDataBase64": "data:image/jpeg;base64,..." }
    /// </summary>
    [HttpPost("upload")]
    public IActionResult Upload([FromBody] FaceUploadRequest req)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        if (string.IsNullOrEmpty(req.Pin) || string.IsNullOrEmpty(req.FaceDataBase64))
            return BadRequest(new { success = false, message = "Pin và FaceDataBase64 không được để trống" });

        var result = _zk.UploadFace(req.Pin, req.FaceDataBase64);

        if (result.Success)
            return Ok(new { success = true, message = result.Message });

        return BadRequest(new { success = false, message = result.Message, errorCode = result.ErrorCode });
    }

    /// <summary>
    /// GET /api/face/{pin}
    /// Download face template từ thiết bị (base64)
    /// </summary>
    [HttpGet("{pin}")]
    public IActionResult Download(string pin)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        var result = _zk.DownloadFace(pin);

        if (result.Success)
            return Ok(new { success = true, faceDataBase64 = result.FaceDataBase64, length = result.Length });

        return NotFound(new { success = false, message = $"Không tìm thấy face template cho user {pin}" });
    }

    /// <summary>
    /// DELETE /api/face/{pin}
    /// Xóa face template của user trên thiết bị
    /// </summary>
    [HttpDelete("{pin}")]
    public IActionResult Delete(string pin)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        bool ok = _zk.DeleteFace(pin);
        return Ok(new { success = ok, message = ok ? $"Đã xóa face template user {pin}" : "Xóa thất bại" });
    }

    /// <summary>
    /// POST /api/face/upload-batch
    /// Upload nhiều face template cùng lúc
    /// Body: [{ "pin": "00001", "faceDataBase64": "..." }, ...]
    /// </summary>
    [HttpPost("upload-batch")]
    public IActionResult UploadBatch([FromBody] List<FaceUploadRequest> requests)
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });

        int successCount = 0, failCount = 0;
        var results = new List<object>();

        foreach (var req in requests)
        {
            if (string.IsNullOrEmpty(req.FaceDataBase64))
            {
                results.Add(new { pin = req.Pin, success = false, message = "Không có ảnh" });
                failCount++;
                continue;
            }

            var result = _zk.UploadFace(req.Pin, req.FaceDataBase64);
            if (result.Success) successCount++; else failCount++;
            results.Add(new { pin = req.Pin, success = result.Success, message = result.Message });
        }

        return Ok(new
        {
            success = failCount == 0,
            message = $"Upload face: {successCount} thành công, {failCount} thất bại",
            results
        });
    }

    /// <summary>
    /// POST /api/face/push-photo
    /// (ADMS) Đưa lệnh đẩy ảnh xuống máy chấm công thông qua giao thức Push
    /// Query param: sn (Serial Number của máy)
    /// </summary>
    [HttpPost("push-photo")]
    public IActionResult PushPhotoAdms([FromBody] FaceUploadRequest req, [FromQuery] string? sn)
    {
        if (string.IsNullOrEmpty(req.Pin) || string.IsNullOrEmpty(req.FaceDataBase64))
            return BadRequest(new { success = false, message = "Pin và FaceDataBase64 không được trống" });

        if (string.IsNullOrEmpty(sn))
            return BadRequest(new { success = false, message = "Thiếu query tham số sn (Serial Number)" });

        try
        {
            string base64 = req.FaceDataBase64.Contains(",") ? req.FaceDataBase64.Split(',')[1] : req.FaceDataBase64;
            byte[] imageBytes = System.Convert.FromBase64String(base64);

            // Tạo lệnh cập nhật ảnh khuôn mặt (Visible Light Face) qua ADMS cho dòng máy mới (như Sense 7A)
            // Dùng bảng 'biophoto' với Type=9 dành cho Visible Light Face.
            string command = $"C:1:DATA UPDATE biophoto PIN={req.Pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
            
            var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
            if (admsQueue == null)
            {
                return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });
            }

            admsQueue.EnqueueCommand(sn, command);

            return Ok(new { success = true, message = $"Đã đưa lệnh tải ảnh cho PIN {req.Pin} vào hàng đợi của thiết bị {sn}" });
        }
        catch (System.Exception ex)
        {
            return StatusCode(500, new { success = false, message = $"Lỗi xử lý ảnh: {ex.Message}" });
        }
    }

    /// <summary>
    /// POST /api/face/push-folder
    /// (ADMS) Đọc tất cả ảnh .jpg trong 1 thư mục (ví dụ từ USB) và đẩy xuống toàn bộ máy chấm công qua ADMS
    /// Query param: folderPath (đường dẫn thư mục chứa ảnh .jpg)
    /// </summary>
    [HttpPost("push-folder")]
    public IActionResult PushFolderAdms([FromQuery] string folderPath = @"D:\Workspace\Standalone SDK\data-zkface\biophoto\face")
    {
        try
        {
            if (!System.IO.Directory.Exists(folderPath))
            {
                return BadRequest(new { success = false, message = $"Thư mục không tồn tại: {folderPath}" });
            }

            var files = System.IO.Directory.GetFiles(folderPath, "*.jpg");
            if (files.Length == 0)
            {
                return Ok(new { success = true, message = "Không tìm thấy file .jpg nào trong thư mục." });
            }

            var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
            if (admsQueue == null)
            {
                return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });
            }

            int count = 0;
            foreach (var file in files)
            {
                string pin = System.IO.Path.GetFileNameWithoutExtension(file);
                byte[] imageBytes = System.IO.File.ReadAllBytes(file);
                string base64 = System.Convert.ToBase64String(imageBytes);

                string command = $"C:{DateTime.Now.Ticks + count}:DATA UPDATE biophoto PIN={pin}\tType=9\tSize={imageBytes.Length}\tContent={base64}";
                admsQueue.BroadcastCommand(command, excludeSn: null);
                count++;
            }

            return Ok(new { success = true, message = $"Đã đẩy {count} ảnh khuôn mặt vào hàng đợi ADMS cho tất cả các máy!" });
        }
        catch (System.Exception ex)
        {
            return StatusCode(500, new { success = false, message = $"Lỗi xử lý thư mục ảnh: {ex.Message}" });
        }
    }

    /// <summary>
    /// POST /api/face/sync-all

    /// Tự động quét và đồng bộ chéo khuôn mặt giữa tất cả các máy đang kết nối.
    /// Nếu máy A có khuôn mặt của nhân viên X mà máy B chưa có, khuôn mặt sẽ được sao chép sang máy B.
    /// </summary>
    [HttpPost("sync-all")]
    public IActionResult CrossSyncFaces()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị nào" });

        try
        {
            var scopeFactory = HttpContext.RequestServices.GetRequiredService<IServiceScopeFactory>();

            // Chạy đồng bộ chéo dưới nền để tránh bị ngắt kết nối do quá thời gian (Timeout 504 Gateway)
            System.Threading.Tasks.Task.Run(() => 
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var dbPins = db.Users.Select(u => u.Pin).ToList();

                    var result = _zk.CrossSyncFaces(dbPins);
                    if (result.Messages.Count > 0)
                    {
                        System.Console.WriteLine($"[CrossSync] Các lỗi chi tiết:");
                        foreach (var msg in result.Messages)
                        {
                            System.Console.WriteLine($"  - {msg}");
                            try { System.IO.File.AppendAllText("api_requests.log", $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}] [CrossSync] Lỗi: {msg}\n"); } catch { }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    System.Console.WriteLine($"[CrossSync] Lỗi chạy nền: {ex.Message}");
                }
            });

            return Ok(new 
            { 
                success = true, 
                message = "Hệ thống đang tiến hành đồng bộ chéo dưới nền. Quá trình này sẽ mất từ 1 đến 3 phút tùy số lượng khuôn mặt. Vui lòng làm mới bảng điều khiển sau ít phút để xem kết quả."
            });
        }
        catch (System.Exception ex)
        {
            return StatusCode(500, new { success = false, message = $"Lỗi đồng bộ chéo: {ex.Message}" });
        }
    }
    /// <summary>
    /// GET /api/face/diff
    /// Kiểm tra và in ra log danh sách các PIN có khuôn mặt ở máy này nhưng không có ở máy kia
    /// </summary>
    [HttpGet("diff")]
    public IActionResult CompareFaces()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị nào" });

        System.Threading.Tasks.Task.Run(() => 
        {
            void LogDiff(string msg) {
                System.Console.WriteLine(msg);
                try { System.IO.File.AppendAllText("api_requests.log", $"[{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}\n"); } catch { }
            }

            try
            {
                var connected = _zk.GetAllConnections(); 
                if (connected.Count < 2) return;

                var conn1 = connected[0];
                var conn2 = connected[1];

                LogDiff($"[FaceDiff] Bat dau so sanh khuon mat giua {conn1.DeviceIP} va {conn2.DeviceIP}");

                LogDiff("[FaceDiff] Dang tai du lieu tu thiet bi vao bo nho dem (Memory Cache)...");
                _zk.LoadAllFacesToMemory();

                var allUsers = _zk.GetAllUsers();
                
                var facesOn1 = new System.Collections.Generic.HashSet<string>();
                var facesOn2 = new System.Collections.Generic.HashSet<string>();

                LogDiff("[FaceDiff] Bat dau quet song song tren ca 2 may...");

                var task1 = System.Threading.Tasks.Task.Run(() => {
                    int c1 = 0;
                    foreach (var u in allUsers) {
                        c1++;
                        if (c1 % 200 == 0) LogDiff($"[FaceDiff - May 1] Da quet {c1}/{allUsers.Count} users...");
                        if (conn1.CheckUserFace(u.Pin)) facesOn1.Add(u.Pin);
                    }
                });

                var task2 = System.Threading.Tasks.Task.Run(() => {
                    int c2 = 0;
                    foreach (var u in allUsers) {
                        c2++;
                        if (c2 % 200 == 0) LogDiff($"[FaceDiff - May 2] Da quet {c2}/{allUsers.Count} users...");
                        if (conn2.CheckUserFace(u.Pin)) facesOn2.Add(u.Pin);
                    }
                });

                System.Threading.Tasks.Task.WaitAll(task1, task2);

                var missingOn1 = new System.Collections.Generic.List<string>();
                var missingOn2 = new System.Collections.Generic.List<string>();

                foreach(var u in allUsers) {
                    bool face1 = facesOn1.Contains(u.Pin);
                    bool face2 = facesOn2.Contains(u.Pin);
                    if (face1 && !face2) missingOn2.Add(u.Pin);
                    if (!face1 && face2) missingOn1.Add(u.Pin);
                }

                string msg1 = $"[FaceDiff] Quet xong! Co {missingOn1.Count} nguoi CO mat o {conn2.DeviceIP} nhung THIEU mat o {conn1.DeviceIP}: " + string.Join(", ", missingOn1);
                string msg2 = $"[FaceDiff] Co {missingOn2.Count} nguoi CO mat o {conn1.DeviceIP} nhung THIEU mat o {conn2.DeviceIP}: " + string.Join(", ", missingOn2);
                
                LogDiff(msg1);
                LogDiff(msg2);
                LogDiff("[FaceDiff] Ket thuc so sanh.");
            }
            catch (System.Exception ex)
            {
                LogDiff($"[FaceDiff] Loi xay ra: {ex.Message}\n{ex.StackTrace}");
            }
        });

        return Ok(new { success = true, message = "Đang tiến hành quét và so sánh khuôn mặt dưới nền. Vui lòng xem kết quả trong terminal hoặc api_requests.log sau khoảng 2 phút." });
    }
}

public record FaceUploadRequest(string Pin, string FaceDataBase64);
