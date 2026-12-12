using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace ZKFaceAPI.Services;

public class ADMSDeviceInfo
{
    public string SN { get; set; } = "";
    public string IPAddress { get; set; } = "";
    public DateTime LastSeen { get; set; } = DateTime.MinValue;
}

/// <summary>
/// Service lưu trữ hàng đợi các lệnh Push (ADMS) gửi xuống thiết bị ZKTeco
/// + Cache cục bộ khuôn mặt Visible Light (BIODATA) để đồng bộ chéo qua mạng LAN (không cần USB)
/// </summary>
public class ADMSQueueService
{
    // Cấu trúc: Từng máy (theo Serial Number - SN) sẽ có một hàng đợi lệnh riêng
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _queues = new(StringComparer.OrdinalIgnoreCase);

    // Lưu trữ thông tin thiết bị đang online
    private readonly ConcurrentDictionary<string, ADMSDeviceInfo> _activeDevices = new(StringComparer.OrdinalIgnoreCase);

    // Cache khuôn mặt Visible Light (BIODATA): key = "{Pin}_{Type}_{No}_{Index}", value = payload "BIODATA Pin=..."
    private readonly ConcurrentDictionary<string, string> _biodataCache = new(StringComparer.OrdinalIgnoreCase);

    // Theo dõi các khuôn mặt đã biết có mặt trên từng máy (SN -> HashSet of key) để tránh đẩy trùng lặp
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _deviceKnownBio = new(StringComparer.OrdinalIgnoreCase);

    // Ghi nhận phiên bản thuật toán khuôn mặt (MajorVer, vd "39" hoặc "40") của từng máy
    private readonly ConcurrentDictionary<string, string> _deviceMajorVer = new(StringComparer.OrdinalIgnoreCase);

    // Bộ đếm Command ID số nguyên dương (chuẩn ZKTeco Push Protocol)
    private int _cmdCounter = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 100000000);

    private readonly object _cacheFileLock = new();
    private readonly string _cacheFilePath;

    public ADMSQueueService()
    {
        // Khóa sẵn phiên bản MajorVer=39 cho máy đời cũ MB80SL (.219) để ngay cả khi vừa khởi động lại Service cũng không bao giờ bắn nhầm gói MajorVer=40 sang làm mất mặt trên .219
        _deviceMajorVer["2145251301666"] = "39";
        _cacheFilePath = Path.Combine(AppContext.BaseDirectory, "biodata_cache.txt");
        LoadBiodataCacheFromDisk();
    }

    public int NextCommandId() => Interlocked.Increment(ref _cmdCounter);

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
    /// Lấy tất cả thiết bị từng kết nối ADMS (kèm số lệnh đang chờ trong hàng đợi)
    /// </summary>
    public List<object> GetQueueSummary()
    {
        var allSns = _activeDevices.Keys.Union(_queues.Keys, StringComparer.OrdinalIgnoreCase).Distinct(StringComparer.OrdinalIgnoreCase);
        var result = new List<object>();
        var cutoff = DateTime.Now.AddMinutes(-5);

        foreach (var sn in allSns)
        {
            _activeDevices.TryGetValue(sn, out var info);
            int pending = _queues.TryGetValue(sn, out var q) ? q.Count : 0;
            int knownBio = _deviceKnownBio.TryGetValue(sn, out var bioSet) ? bioSet.Count : 0;
            _deviceMajorVer.TryGetValue(sn, out var majorVer);

            result.Add(new
            {
                sn,
                ip = info?.IPAddress ?? "",
                online = info != null && info.LastSeen >= cutoff,
                lastSeen = info?.LastSeen,
                majorVer = majorVer ?? "",
                pendingCommands = pending,
                knownBiodataCount = knownBio
            });
        }
        return result;
    }

    public int CachedBiodataCount => _biodataCache.Count;

    public Dictionary<string, int> GetCachedBiodataCountByVersion()
    {
        return _biodataCache.Values
            .GroupBy(v => ExtractMajorVer(v))
            .ToDictionary(g => string.IsNullOrEmpty(g.Key) ? "unknown" : $"MajorVer={g.Key}", g => g.Count());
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
    /// Xóa hàng đợi lệnh của một thiết bị (nếu cần reset)
    /// </summary>
    public int ClearQueue(string sn)
    {
        if (string.IsNullOrEmpty(sn)) return 0;
        if (_queues.TryRemove(sn, out var removed))
            return removed.Count;
        return 0;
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
    /// Lưu BIODATA vào cache (RAM + ổ cứng) và tự động đẩy sang các máy còn lại chưa có
    /// </summary>
    public int CacheAndBroadcastBiodata(string sourceSn, string biodataPayload, IEnumerable<string>? extraTargetSns = null)
    {
        if (string.IsNullOrWhiteSpace(biodataPayload)) return 0;

        string normalized = biodataPayload.Trim();
        if (!normalized.StartsWith("BIODATA ", StringComparison.OrdinalIgnoreCase) &&
            !normalized.StartsWith("BIODATA\t", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "BIODATA " + normalized;
        }

        string majorVer = ExtractMajorVer(normalized);
        string key = ExtractBioKey(normalized);
        bool isNewToCache = false;
        _biodataCache.AddOrUpdate(key, _ => { isNewToCache = true; return normalized; }, (_, oldVal) =>
        {
            if (oldVal != normalized) { isNewToCache = true; return normalized; }
            return oldVal;
        });

        if (isNewToCache)
        {
            AppendBiodataToDisk(key, normalized);
        }

        // Đánh dấu máy nguồn đã có khuôn mặt này + ghi nhận MajorVer của máy nguồn
        if (!string.IsNullOrEmpty(sourceSn))
        {
            var srcSet = _deviceKnownBio.GetOrAdd(sourceSn, _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));
            srcSet[key] = 1;
            if (!string.IsNullOrEmpty(majorVer))
                _deviceMajorVer[sourceSn] = majorVer;
        }

        // Danh sách máy đích (tất cả máy ADMS online + máy đích bổ sung nếu có)
        var targetSns = new HashSet<string>(_activeDevices.Keys, StringComparer.OrdinalIgnoreCase);
        if (extraTargetSns != null)
        {
            foreach (var sn in extraTargetSns)
            {
                if (!string.IsNullOrWhiteSpace(sn)) targetSns.Add(sn);
            }
        }

        int queuedCount = 0;
        foreach (var targetSn in targetSns)
        {
            if (!string.IsNullOrEmpty(sourceSn) && targetSn.Equals(sourceSn, StringComparison.OrdinalIgnoreCase))
                continue;

            // Nếu đã biết MajorVer của máy đích mà khác MajorVer của khuôn mặt này -> bỏ qua (tránh lỗi Return=-30)
            if (!string.IsNullOrEmpty(majorVer) &&
                _deviceMajorVer.TryGetValue(targetSn, out var targetVer) &&
                !string.IsNullOrEmpty(targetVer) &&
                !targetVer.Equals(majorVer, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var targetSet = _deviceKnownBio.GetOrAdd(targetSn, _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));
            if (targetSet.TryAdd(key, 1))
            {
                int cmdId = NextCommandId();
                EnqueueCommand(targetSn, $"C:{cmdId}:DATA UPDATE {normalized}");
                queuedCount++;
            }
        }

        return queuedCount;
    }

    /// <summary>
    /// Đẩy toàn bộ BIODATA đang có trong cache xuống một máy đích cụ thể (lọc đúng MajorVer để tránh lỗi -30)
    /// </summary>
    public int PushCachedBiodataToDevice(string targetSn, bool forceAll = false, string? onlyMajorVer = null)
    {
        if (string.IsNullOrWhiteSpace(targetSn)) return 0;

        string? filterVer = !string.IsNullOrWhiteSpace(onlyMajorVer)
            ? onlyMajorVer.Trim()
            : (_deviceMajorVer.TryGetValue(targetSn, out var knownVer) ? knownVer : null);

        var targetSet = _deviceKnownBio.GetOrAdd(targetSn, _ => new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase));
        if (forceAll) targetSet.Clear();

        int pushed = 0;
        foreach (var kv in _biodataCache)
        {
            if (!string.IsNullOrEmpty(filterVer))
            {
                string itemVer = ExtractMajorVer(kv.Value);
                if (!string.IsNullOrEmpty(itemVer) && !itemVer.Equals(filterVer, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            if (forceAll || targetSet.TryAdd(kv.Key, 1))
            {
                int cmdId = NextCommandId();
                EnqueueCommand(targetSn, $"C:{cmdId}:DATA UPDATE {kv.Value}");
                pushed++;
            }
        }
        return pushed;
    }

    /// <summary>
    /// Xóa bản ghi BIODATA cũ/kẹt của 1 PIN cụ thể trên máy đích rồi nạp lại từ cache (hoặc file BACKUP nếu cần MajorVer=39)
    /// </summary>
    public int ResyncCachedPin(string targetSn, string pin, bool deleteFirst = true, string? onlyMajorVer = "40")
    {
        if (string.IsNullOrWhiteSpace(targetSn) || string.IsNullOrWhiteSpace(pin)) return 0;

        string? matchedPayload = FindValidBiodataInCollection(_biodataCache.Values, pin, onlyMajorVer);

        // Nếu không có trong cache RAM (ví dụ MajorVer=39 đã lọc bỏ khỏi cache chính), tìm thêm trong biodata_cache_BACKUP.txt
        if (matchedPayload == null)
        {
            string backupPath = Path.Combine(AppContext.BaseDirectory, "biodata_cache_BACKUP.txt");
            if (File.Exists(backupPath))
            {
                try
                {
                    var backupLines = File.ReadLines(backupPath)
                        .Select(l => { int s = l.IndexOf("||", StringComparison.Ordinal); return s > 0 ? l.Substring(s + 2) : l; });
                    matchedPayload = FindValidBiodataInCollection(backupLines, pin, onlyMajorVer);
                }
                catch { }
            }
        }

        if (matchedPayload == null) return 0;

        if (deleteFirst)
        {
            EnqueueCommand(targetSn, $"C:{NextCommandId()}:DATA DELETE biodata Pin={pin}");
        }

        EnqueueCommand(targetSn, $"C:{NextCommandId()}:DATA UPDATE {matchedPayload}");
        return 1;
    }

    private static string? FindValidBiodataInCollection(IEnumerable<string> payloads, string pin, string? onlyMajorVer)
    {
        foreach (var val in payloads)
        {
            if (string.IsNullOrWhiteSpace(val)) continue;
            if (!val.Contains($"Pin={pin}\t", StringComparison.OrdinalIgnoreCase) &&
                !val.Contains($"Pin={pin} ", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(onlyMajorVer))
            {
                string ver = ExtractMajorVer(val);
                if (!string.IsNullOrEmpty(ver) && !ver.Equals(onlyMajorVer.Trim(), StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            // Bỏ qua bản ghi rỗng (Tmp=) hoặc bản ghi lỗi toàn chữ AAAA... (20KB)
            if (val.Length >= 300 && !val.Contains("Tmp=AAAAAAAAAAAAAAAA", StringComparison.OrdinalIgnoreCase))
            {
                return val;
            }
        }
        return null;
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

    /// <summary>
    /// Lấy một lô nhiều lệnh (tối đa maxCount lệnh hoặc maxBytes ký tự) trong 1 lần polling /iclock/getrequest
    /// giúp đồng bộ vài nghìn khuôn mặt nhanh gấp 10 lần qua mạng LAN
    /// </summary>
    public List<string> DequeueCommands(string sn, int maxCount = 10, int maxBytes = 60000)
    {
        var batch = new List<string>();
        if (string.IsNullOrEmpty(sn)) return batch;
        if (!_queues.TryGetValue(sn, out var queue)) return batch;

        int totalBytes = 0;
        while (batch.Count < maxCount && queue.TryPeek(out var next))
        {
            if (batch.Count > 0 && totalBytes + next.Length + 2 > maxBytes)
                break;

            if (queue.TryDequeue(out var cmd))
            {
                batch.Add(cmd);
                totalBytes += cmd.Length + 1;
            }
        }
        return batch;
    }

    private static string ExtractMajorVer(string biodataLine)
    {
        if (string.IsNullOrEmpty(biodataLine)) return "";
        var parts = biodataLine.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in parts)
        {
            if (p.StartsWith("MajorVer=", StringComparison.OrdinalIgnoreCase))
                return p.Substring(9);
        }
        return "";
    }

    private static string ExtractBioKey(string biodataLine)
    {
        string pin = "", type = "9", no = "0", index = "0", majorVer = "";
        var parts = biodataLine.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in parts)
        {
            if (p.StartsWith("Pin=", StringComparison.OrdinalIgnoreCase)) pin = p.Substring(4);
            else if (p.StartsWith("Type=", StringComparison.OrdinalIgnoreCase)) type = p.Substring(5);
            else if (p.StartsWith("No=", StringComparison.OrdinalIgnoreCase)) no = p.Substring(3);
            else if (p.StartsWith("Index=", StringComparison.OrdinalIgnoreCase)) index = p.Substring(6);
            else if (p.StartsWith("MajorVer=", StringComparison.OrdinalIgnoreCase)) majorVer = p.Substring(9);
        }
        if (string.IsNullOrEmpty(pin))
            return $"HASH_{biodataLine.GetHashCode()}";
        return string.IsNullOrEmpty(majorVer) ? $"{pin}_{type}_{no}_{index}" : $"{pin}_{type}_{no}_{index}_v{majorVer}";
    }

    private void AppendBiodataToDisk(string key, string payload)
    {
        try
        {
            lock (_cacheFileLock)
            {
                File.AppendAllText(_cacheFilePath, $"{key}||{payload}\n");
            }
        }
        catch { }
    }

    private void LoadBiodataCacheFromDisk()
    {
        try
        {
            if (!File.Exists(_cacheFilePath)) return;
            foreach (var line in File.ReadLines(_cacheFilePath))
            {
                int sep = line.IndexOf("||", StringComparison.Ordinal);
                if (sep > 0)
                {
                    string payload = line.Substring(sep + 2);
                    if (!string.IsNullOrWhiteSpace(payload))
                    {
                        string key = ExtractBioKey(payload);
                        _biodataCache[key] = payload;
                    }
                }
            }
        }
        catch { }
    }
}
