// =====================================================
// DeviceController.cs - Endpoint kết nối và thông tin thiết bị
// =====================================================

using Microsoft.AspNetCore.Mvc;
using ZKFaceAPI.Services;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DeviceController : ControllerBase
{
    private readonly ZKService _zk;
    private readonly IConfiguration _config;

    public DeviceController(ZKService zk, IConfiguration config)
    {
        _zk = zk;
        _config = config;
    }

    /// <summary>GET /api/device/status — Trạng thái kết nối hiện tại</summary>
    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        return Ok(new
        {
            connected = _zk.IsConnected,
            machineNumber = _zk.MachineNumber
        });
    }

    /// <summary>GET /api/device/all-status — Trạng thái của tất cả các máy</summary>
    [HttpGet("all-status")]
    public IActionResult GetAllStatus()
    {
        var configuredDevices = _config.GetSection("ZKDevices").Get<List<ZKDeviceConfig>>() ?? new List<ZKDeviceConfig>();
        
        // Convert to dynamic list for easy manipulation
        var allDevices = configuredDevices.Select(c => new
        {
            ip = c.IP,
            connected = false,
            info = (object?)null
        }).ToList();

        var connectedDevices = _zk.GetAllDevicesStatus() as List<dynamic>; // It returns List<object> with dynamic properties in ZKService

        // Merge connected status and any manual connections not in config
        var resultList = new List<object>();

        foreach (var cDev in allDevices)
        {
            // Find if this configured IP is actually connected
            // Using reflection/dynamic since ZKService returned anonymous types cast to object
            var activeConn = connectedDevices?.FirstOrDefault(d => 
            {
                var type = d.GetType();
                var ipProp = type.GetProperty("ip");
                return ipProp != null && (string)ipProp.GetValue(d) == cDev.ip;
            });

            if (activeConn != null)
            {
                resultList.Add(activeConn);
                connectedDevices?.Remove(activeConn); // Mark as processed
            }
            else
            {
                resultList.Add(cDev);
            }
        }

        // Add remaining manual connections that weren't in appsettings.json
        if (connectedDevices != null)
        {
            foreach (var activeConn in connectedDevices)
            {
                resultList.Add(activeConn);
            }
        }

        return Ok(new
        {
            success = true,
            data = resultList
        });
    }

    /// <summary>POST /api/device/connect — Kết nối TCP/IP</summary>
    [HttpPost("connect")]
    public IActionResult Connect([FromBody] ConnectTcpRequest req)
    {
        var result = _zk.ConnectTCP(
            req.Ip,
            req.Port,
            req.CommKey,
            req.MachineNumber
        );

        if (result.Success)
        {
            // Lấy luôn thông tin thiết bị sau khi kết nối
            try
            {
                var info = _zk.GetDeviceInfo();
                return Ok(new { success = true, message = result.Message, deviceInfo = info });
            }
            catch
            {
                return Ok(new { success = true, message = result.Message, deviceInfo = (object?)null });
            }
        }

        return BadRequest(new { success = false, message = result.Message, errorCode = result.ErrorCode });
    }

    /// <summary>POST /api/device/connect-rs — Kết nối RS485</summary>
    [HttpPost("connect-rs")]
    public IActionResult ConnectRS([FromBody] ConnectRsRequest req)
    {
        var result = _zk.ConnectRS(req.PortNum, req.DeviceId, req.BaudRate, req.CommKey);
        if (result.Success)
            return Ok(new { success = true, message = result.Message });
        return BadRequest(new { success = false, message = result.Message, errorCode = result.ErrorCode });
    }

    /// <summary>POST /api/device/disconnect — Ngắt kết nối</summary>
    [HttpPost("disconnect")]
    public IActionResult Disconnect()
    {
        _zk.Disconnect();
        return Ok(new { success = true, message = "Đã ngắt kết nối thiết bị" });
    }

    /// <summary>GET /api/device/info — Thông tin chi tiết thiết bị</summary>
    [HttpGet("info")]
    public IActionResult GetInfo()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
        try
        {
            var info = _zk.GetDeviceInfo();
            return Ok(new { success = true, data = info });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/device/diagnose-face — Chẩn đoán Face Algorithm trên tất cả các máy</summary>
    [HttpGet("diagnose-face")]
    public IActionResult DiagnoseFace()
    {
        if (!_zk.IsConnected)
            return BadRequest(new { success = false, message = "Chưa kết nối thiết bị" });
        try
        {
            var connections = _zk.GetAllConnections();
            var result = connections.Select(conn =>
            {
                try
                {
                    var info = conn.GetDeviceInfo(forceRefresh: true);
                    return new
                    {
                        ip = conn.DeviceIP,
                        faceAlgorithmVersion = info.FaceAlgorithmVersion,
                        firmwareVersion = info.FirmwareVersion,
                        platform = info.Platform,
                        model = info.Model,
                        faceCount = info.FaceCount,
                        userCount = info.UserCount
                    };
                }
                catch (Exception ex)
                {
                    return new
                    {
                        ip = conn.DeviceIP,
                        faceAlgorithmVersion = "ERROR",
                        firmwareVersion = ex.Message,
                        platform = "",
                        model = "",
                        faceCount = 0,
                        userCount = 0
                    };
                }
            }).ToList();

            return Ok(new { success = true, machines = result });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { success = false, message = ex.Message });
        }
    }

    /// <summary>GET /api/device/time — Thời gian trên thiết bị</summary>
    [HttpGet("time")]
    public IActionResult GetTime()
    {
        if (!_zk.IsConnected) return BadRequest(new { success = false, message = "Chưa kết nối" });
        var t = _zk.GetDeviceTime();
        return Ok(new { success = true, deviceTime = t.ToString("yyyy-MM-dd HH:mm:ss") });
    }

    /// <summary>POST /api/device/sync-time — Đồng bộ thời gian từ server xuống thiết bị</summary>
    [HttpPost("sync-time")]
    public IActionResult SyncTime()
    {
        if (!_zk.IsConnected) return BadRequest(new { success = false, message = "Chưa kết nối" });
        bool ok = _zk.SyncTime();
        return Ok(new { success = ok, message = ok ? "Đã đồng bộ thời gian" : "Đồng bộ thất bại" });
    }

    /// <summary>POST /api/device/restart — Khởi động lại thiết bị</summary>
    [HttpPost("restart")]
    public IActionResult Restart()
    {
        if (!_zk.IsConnected) return BadRequest(new { success = false, message = "Chưa kết nối" });
        bool ok = _zk.RestartDevice();
        return Ok(new { success = ok });
    }

    /// <summary>POST /api/device/unlock — Mở cửa</summary>
    [HttpPost("unlock")]
    public IActionResult Unlock([FromBody] UnlockRequest? req)
    {
        if (!_zk.IsConnected) return BadRequest(new { success = false, message = "Chưa kết nối" });
        bool ok = _zk.UnlockDoor(req?.Delay ?? 10);
        return Ok(new { success = ok, message = ok ? "Cửa đã mở" : "Thất bại" });
    }
}

// ---- Request DTOs ----
public record ConnectTcpRequest(string Ip, int Port = 4370, int CommKey = 0, int MachineNumber = 1);
public record ConnectRsRequest(int PortNum, int DeviceId, int BaudRate = 115200, int CommKey = 0);
public record UnlockRequest(int Delay = 10);
