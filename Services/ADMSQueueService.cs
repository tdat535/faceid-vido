using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace ZKFaceAPI.Services;

public class ADMSDeviceInfo
{
    public string SN { get; set; } = "";
    public string IPAddress { get; set; } = "";
    public DateTime LastSeen { get; set; } = DateTime.MinValue;
}

/// <summary>
/// Service lưu trữ hàng đợi các lệnh Push (ADMS) gửi xuống thiết bị ZKTeco
/// </summary>
public class ADMSQueueService
{
    // Cấu trúc: Từng máy (theo Serial Number - SN) sẽ có một hàng đợi lệnh riêng
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _queues = new(StringComparer.OrdinalIgnoreCase);
    
    // Lưu trữ thông tin thiết bị đang online
    private readonly ConcurrentDictionary<string, ADMSDeviceInfo> _activeDevices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Ghi nhận thiết bị đang hoạt động (gọi từ IclockController)
    /// </summary>
    public void RegisterDevice(string sn, string ipAddress)
    {
        if (string.IsNullOrEmpty(sn)) return;
        
        var info = _activeDevices.GetOrAdd(sn, new ADMSDeviceInfo { SN = sn });
        info.IPAddress = ipAddress;
        info.LastSeen = DateTime.Now;
    }

    /// <summary>
    /// Lấy danh sách các thiết bị vừa kết nối trong vòng 5 phút qua
    /// </summary>
    public List<ADMSDeviceInfo> GetActiveDevices()
    {
        var cutoff = DateTime.Now.AddMinutes(-5);
        return _activeDevices.Values.Where(d => d.LastSeen >= cutoff).ToList();
    }

    /// <summary>
    /// Tìm SN theo địa chỉ IP
    /// </summary>
    public string? GetSnByIp(string ipAddress)
    {
        var device = _activeDevices.Values.FirstOrDefault(d => d.IPAddress == ipAddress || d.IPAddress.Contains(ipAddress));
        return device?.SN;
    }

    /// <summary>
    /// Đưa một lệnh vào hàng đợi của thiết bị cụ thể
    /// </summary>
    public void EnqueueCommand(string sn, string command)
    {
        if (string.IsNullOrEmpty(sn)) return;
        var queue = _queues.GetOrAdd(sn, _ => new ConcurrentQueue<string>());
        queue.Enqueue(command);
    }

    /// <summary>
    /// Đưa một lệnh vào hàng đợi của TẤT CẢ thiết bị (ngoại trừ máy nguồn)
    /// </summary>
    public void BroadcastCommand(string command, string? excludeSn = null)
    {
        foreach (var sn in _activeDevices.Keys)
        {
            if (excludeSn != null && sn.Equals(excludeSn, StringComparison.OrdinalIgnoreCase))
                continue;
                
            EnqueueCommand(sn, command);
        }
    }

    /// <summary>
    /// Lấy lệnh tiếp theo trong hàng đợi (nếu có)
    /// </summary>
    public string? DequeueCommand(string sn)
    {
        if (string.IsNullOrEmpty(sn)) return null;
        if (_queues.TryGetValue(sn, out var queue) && queue.TryDequeue(out var cmd))
        {
            return cmd;
        }
        return null;
    }
}
