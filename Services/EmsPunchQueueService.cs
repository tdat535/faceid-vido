// =====================================================
// EmsPunchQueueService.cs - Queue gom punch, gửi batch lên EMS
// Tối đa 5000 records/lần, flush mỗi 30 giây
// =====================================================

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ZKFaceAPI.Services;

public class EmsPunchRecord
{
    public string pin    { get; set; } = "";
    public string ts     { get; set; } = "";
    public string device { get; set; } = "";
}

/// <summary>
/// Nhận punch từ realtime event, gom vào queue rồi gửi batch lên EMS.
/// Flush mỗi 30 giây hoặc khi đủ 5000 records.
/// Nếu EMS lỗi → giữ lại records trong queue, retry lần flush tiếp theo.
/// </summary>
public class EmsPunchQueueService : BackgroundService
{
    private readonly ConcurrentQueue<EmsPunchRecord> _queue = new();
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private static readonly string LogPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");

    private const int MaxBatchSize   = 5000;
    private const int FlushIntervalMs = 30_000; // 30 giây

    public EmsPunchQueueService(IConfiguration configuration)
    {
        _configuration = configuration;
        _httpClient    = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
    }

    /// <summary>
    /// Gọi từ AttendanceNotificationService mỗi khi có punch mới.
    /// </summary>
    public void Enqueue(string pin, DateTime scanTime, string? deviceName = null)
    {
        var name = deviceName ?? _configuration["EMS:DeviceName"] ?? "cong-chinh";
        _queue.Enqueue(new EmsPunchRecord
        {
            pin    = pin,
            ts     = scanTime.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            device = name
        });

        int count = _queue.Count;
        Log($"[EMS-QUEUE] Enqueued PIN={pin} | Queue size: {count}");

        // Kích hoạt flush sớm nếu đủ batch
        if (count >= MaxBatchSize)
            _ = FlushAsync();
    }

    /// <summary>
    /// Vòng lặp nền: flush mỗi 30 giây
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Log("[EMS-QUEUE] Background flush service started.");
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(FlushIntervalMs, stoppingToken);
            if (!stoppingToken.IsCancellationRequested)
                await FlushAsync();
        }
    }

    /// <summary>
    /// Gom tối đa 5000 records từ queue rồi POST lên EMS.
    /// Nếu lỗi → đưa records trở lại đầu queue.
    /// </summary>
    private async Task FlushAsync()
    {
        if (_queue.IsEmpty) return;

        var emsUrl = _configuration["EMS:PunchesUrl"];
        var emsKey = _configuration["EMS:DeviceKey"];

        if (string.IsNullOrEmpty(emsUrl) || string.IsNullOrEmpty(emsKey))
        {
            Log("[EMS-QUEUE] EMS config trống, bỏ qua flush.");
            return;
        }

        // Dequeue tối đa 5000
        var batch = new List<EmsPunchRecord>(MaxBatchSize);
        while (batch.Count < MaxBatchSize && _queue.TryDequeue(out var record))
            batch.Add(record);

        if (batch.Count == 0) return;

        Log($"[EMS-QUEUE] Đang gửi batch {batch.Count} records lên EMS...");

        try
        {
            var json    = JsonSerializer.Serialize(batch);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            using var req = new HttpRequestMessage(HttpMethod.Post, emsUrl);
            req.Headers.Add("X-ZK-Key", emsKey);
            req.Content = content;

            var resp     = await _httpClient.SendAsync(req);
            string body  = await resp.Content.ReadAsStringAsync();

            if (resp.IsSuccessStatusCode)
            {
                Log($"[EMS-QUEUE] ✅ Gửi thành công {batch.Count} records | Status: {(int)resp.StatusCode} | Response: {body}");
            }
            else
            {
                // EMS trả lỗi → đẩy lại vào queue để retry
                Log($"[EMS-QUEUE] ⚠️ EMS trả lỗi {(int)resp.StatusCode}: {body} → Đẩy lại {batch.Count} records vào queue.");
                foreach (var r in batch)
                    _queue.Enqueue(r);
            }
        }
        catch (Exception ex)
        {
            // Network lỗi → đẩy lại vào queue để retry
            Log($"[EMS-QUEUE] ❌ Network error: {ex.Message} → Đẩy lại {batch.Count} records vào queue.");
            foreach (var r in batch)
                _queue.Enqueue(r);
        }
    }

    private void Log(string message)
    {
        string line = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] {message}\n";
        Console.WriteLine(line.TrimEnd());
        try { File.AppendAllText(LogPath, line, Encoding.UTF8); } catch { }
    }
}
