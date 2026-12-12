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
    public IActionResult PushPhotoAdms([FromBody] FaceUploadRequest req, [FromQuery] string? sn, [FromQuery] bool deleteFirst = true)
    {
        if (string.IsNullOrEmpty(req.Pin) || string.IsNullOrEmpty(req.FaceDataBase64))
            return BadRequest(new { success = false, message = "Pin và FaceDataBase64 không được trống" });

        if (string.IsNullOrEmpty(sn))
            return BadRequest(new { success = false, message = "Thiếu query tham số sn (Serial Number)" });

        try
        {
            string base64 = req.FaceDataBase64.Contains(",") ? req.FaceDataBase64.Split(',')[1] : req.FaceDataBase64;
            byte[] imageBytes = System.Convert.FromBase64String(base64);

            var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
            if (admsQueue == null)
            {
                return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });
            }

            if (deleteFirst)
            {
                // Xóa khuôn mặt lỗi/bị kẹt icon trước khi nạp ảnh mới
                admsQueue.EnqueueCommand(sn, $"C:{admsQueue.NextCommandId()}:DATA DELETE biodata Pin={req.Pin}");
            }

            // Dùng bảng 'biophoto' với Type=9 + FileName để máy tự trích xuất template đúng MajorVer của máy
            string command = $"C:{admsQueue.NextCommandId()}:DATA UPDATE biophoto PIN={req.Pin}\tFileName={req.Pin}.jpg\tType=9\tSize={imageBytes.Length}\tContent={base64}";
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
    /// Đồng bộ chéo khuôn mặt Visible Light (FaceVersion 40 / BIODATA Type=9) qua giao thức ADMS (HTTP LAN - không cần USB).
    /// Khắc phục hoàn toàn lỗi SDK -103 của hàm SetUserFaceStr cũ trên dòng SenseFace 7A / SpeedFace.
    /// </summary>
    [HttpPost("sync-all")]
    public IActionResult CrossSyncFaces([FromQuery] string? sourceSn = null, [FromQuery] string? targetSn = null)
    {
        try
        {
            var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
            if (admsQueue == null)
                return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

            var activeAdms = admsQueue.GetActiveDevices();
            var sdkDevices = _zk.GetAllDevicesStatus() ?? new List<ZKFaceAPI.Models.DeviceStatusDto>();

            // Tìm tất cả SN đang biết từ cả ADMS và SDK
            var allKnownSns = new HashSet<string>(activeAdms.Select(d => d.SN), StringComparer.OrdinalIgnoreCase);
            foreach (var d in sdkDevices)
            {
                if (d.info != null && !string.IsNullOrWhiteSpace(d.info.SerialNumber))
                    allKnownSns.Add(d.info.SerialNumber);
            }

            if (activeAdms.Count == 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Chưa có máy quét nào đang kết nối ADMS (Cloud Server). Vui lòng kiểm tra mục Cài đặt máy chủ đám mây trên máy quét!"
                });
            }

            // 1. Chọn máy nguồn để yêu cầu đẩy toàn bộ BIODATA (Type=9 - Visible Light Face) lên Server
            var querySources = string.IsNullOrWhiteSpace(sourceSn)
                ? activeAdms.Select(d => d.SN).ToList()
                : new List<string> { sourceSn.Trim() };

            foreach (var sn in querySources)
            {
                // Gửi cả 2 chuẩn lệnh ADMS DATA QUERY (tùy firmware ATTPush hoặc Push v2 sẽ phản hồi lệnh phù hợp)
                int id1 = admsQueue.NextCommandId();
                admsQueue.EnqueueCommand(sn, $"C:{id1}:DATA QUERY tablename=biodata,fielddesc=*,filter=Type=9");

                int id2 = admsQueue.NextCommandId();
                admsQueue.EnqueueCommand(sn, $"C:{id2}:DATA QUERY BIODATA Type=9");
            }

            // 2. Nếu Server đã có sẵn cache BIODATA từ trước, đẩy ngay xuống máy đích
            int pushedFromCache = 0;
            var targets = string.IsNullOrWhiteSpace(targetSn)
                ? allKnownSns.ToList()
                : new List<string> { targetSn.Trim() };

            foreach (var tSn in targets)
            {
                if (!string.IsNullOrWhiteSpace(sourceSn) && tSn.Equals(sourceSn, StringComparison.OrdinalIgnoreCase))
                    continue;
                pushedFromCache += admsQueue.PushCachedBiodataToDevice(tSn, forceAll: false);
            }

            // Cảnh báo nếu có máy đang kết nối SDK nhưng chưa bật Cloud Server (ADMS)
            var activeSnSet = new HashSet<string>(activeAdms.Select(d => d.SN), StringComparer.OrdinalIgnoreCase);
            var notOnAdms = sdkDevices
                .Where(d => d.connected && d.info != null && !string.IsNullOrWhiteSpace(d.info.SerialNumber) && !activeSnSet.Contains(d.info.SerialNumber))
                .Select(d => $"{d.ip} (SN: {d.info!.SerialNumber})")
                .ToList();

            string warn = notOnAdms.Count > 0
                ? $" Lưu ý: Các máy chưa kết nối Cloud Server (ADMS): {string.Join(", ", notOnAdms)} — cần bật Cloud Server trên máy đó để tự hút khuôn mặt về."
                : "";

            return Ok(new
            {
                success = true,
                message = $"Đã gửi lệnh đồng bộ khuôn mặt Visible Light qua ADMS cho {querySources.Count} máy ({string.Join(", ", querySources)}). Cache hiện có {admsQueue.CachedBiodataCount} mặt (đã xếp hàng {pushedFromCache} lệnh từ cache).{warn}",
                activeAdmsDevices = activeAdms,
                missingAdmsDevices = notOnAdms,
                cachedFaces = admsQueue.CachedBiodataCount,
                pushedFromCache
            });
        }
        catch (System.Exception ex)
        {
            return StatusCode(500, new { success = false, message = $"Lỗi đồng bộ chéo ADMS: {ex.Message}" });
        }
    }

    /// <summary>
    /// GET /api/face/adms-status — Theo dõi tiến độ đồng bộ khuôn mặt ADMS theo thời gian thực
    /// </summary>
    [HttpGet("adms-status")]
    public IActionResult GetAdmsSyncStatus()
    {
        var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
        if (admsQueue == null)
            return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

        return Ok(new
        {
            success = true,
            cachedFaces = admsQueue.CachedBiodataCount,
            cachedByVersion = admsQueue.GetCachedBiodataCountByVersion(),
            devices = admsQueue.GetQueueSummary()
        });
    }

    /// <summary>
    /// POST /api/face/push-cached-faces — Đẩy toàn bộ khuôn mặt BIODATA đã lưu trong cache Server xuống 1 máy đích cụ thể
    /// </summary>
    [HttpPost("push-cached-faces")]
    public IActionResult PushCachedFaces([FromQuery] string targetSn, [FromQuery] string? majorVer = null, [FromQuery] bool forceAll = true)
    {
        if (string.IsNullOrWhiteSpace(targetSn))
            return BadRequest(new { success = false, message = "Thiếu tham số targetSn (Serial máy đích)" });

        var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
        if (admsQueue == null)
            return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

        int count = admsQueue.PushCachedBiodataToDevice(targetSn.Trim(), forceAll: forceAll, onlyMajorVer: majorVer);
        return Ok(new
        {
            success = true,
            message = $"Đã xếp hàng {count} khuôn mặt Visible Light (MajorVer={majorVer ?? "auto"}) từ Cache Server để đẩy xuống máy {targetSn}!",
            queuedCount = count,
            cachedFaces = admsQueue.CachedBiodataCount
        });
    }

    /// <summary>
    /// POST /api/face/resync-pin — Xóa bản ghi BIODATA cũ/lỗi của danh sách PIN rồi nạp lại từ Cache Server (hoặc file BACKUP)
    /// </summary>
    [HttpPost("resync-pin")]
    public IActionResult ResyncPins([FromQuery] string targetSn, [FromQuery] string pins, [FromQuery] bool deleteFirst = true, [FromQuery] string majorVer = "40")
    {
        if (string.IsNullOrWhiteSpace(targetSn) || string.IsNullOrWhiteSpace(pins))
            return BadRequest(new { success = false, message = "Thiếu targetSn hoặc pins" });

        var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
        if (admsQueue == null)
            return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

        int count = 0;
        var pinList = pins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in pinList)
        {
            count += admsQueue.ResyncCachedPin(targetSn.Trim(), p, deleteFirst: deleteFirst, onlyMajorVer: majorVer);
        }

        return Ok(new
        {
            success = true,
            message = $"Đã xếp hàng xóa & nạp lại {count}/{pinList.Length} PIN (MajorVer={majorVer}) cho máy {targetSn} (deleteFirst={deleteFirst}).",
            queuedCount = count
        });
    }

    /// <summary>
    /// POST /api/face/query-biophoto — Bật cờ BioPhotoFun/TransFlag và thử rút ảnh JPG (biophoto/userpic) từ máy .33 chuyển sang .219
    /// </summary>
    [HttpPost("query-biophoto")]
    public IActionResult QueryBioPhoto([FromQuery] string sourceSn = "2145260600329", [FromQuery] string pin = "8816334")
    {
        var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
        if (admsQueue == null)
            return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

        string sn = sourceSn.Trim();
        string p = pin.Trim();

        // 1. Bật cờ cho phép máy đẩy ảnh BioPhoto / UserPic lên Server khi có người đăng ký mặt mới (chuẩn 12-bit mask)
        admsQueue.EnqueueCommand(sn, $"C:{admsQueue.NextCommandId()}:SET OPTION BioPhotoFun=1");
        admsQueue.EnqueueCommand(sn, $"C:{admsQueue.NextCommandId()}:SET OPTION TransFlag=110111101111");

        // 2. Thử truy vấn với tên cột phân biệt hoa thường chuẩn (Pin= thay vì PIN=) cho cả biophoto & userpic
        admsQueue.EnqueueCommand(sn, $"C:{admsQueue.NextCommandId()}:DATA QUERY tablename=biophoto,fielddesc=*,filter=Pin={p}");
        admsQueue.EnqueueCommand(sn, $"C:{admsQueue.NextCommandId()}:DATA QUERY tablename=userpic,fielddesc=*,filter=Pin={p}");

        return Ok(new
        {
            success = true,
            message = $"Đã bật cờ BioPhotoFun=1 trên {sn} và gửi lệnh lấy ảnh (Pin={p}). Kiểm tra log sau 6 giây."
        });
    }

    /// <summary>
    /// POST /api/face/remote-enroll — Kích hoạt camera máy .33 quét đăng ký mặt từ xa (MODE=1 ép máy đẩy cả biodata v40 + ảnh JPG biophoto lên cho đủ cả 4 máy!)
    /// </summary>
    [HttpPost("remote-enroll")]
    public IActionResult RemoteEnrollFace([FromQuery] string sn = "2145260600329", [FromQuery] string pin = "")
    {
        if (string.IsNullOrWhiteSpace(pin))
            return BadRequest(new { success = false, message = "Thiếu mã PIN cần đăng ký khuôn mặt" });

        var admsQueue = HttpContext.RequestServices.GetService(typeof(ADMSQueueService)) as ADMSQueueService;
        if (admsQueue == null)
            return StatusCode(500, new { success = false, message = "ADMSQueueService chưa được đăng ký." });

        int id = admsQueue.NextCommandId();
        admsQueue.EnqueueCommand(sn.Trim(), $"C:{id}:ENROLL_BIO TYPE=9 NO=0 PIN={pin.Trim()} RETRY=3 OVERWRITE=1 MODE=1");

        return Ok(new
        {
            success = true,
            message = $"Đã bật camera đăng ký mặt từ xa cho PIN {pin} trên máy {sn} (MODE=1 -> tự đẩy ảnh sang cả 4 máy)!"
        });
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
