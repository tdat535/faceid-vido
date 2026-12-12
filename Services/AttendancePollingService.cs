// =====================================================
// AttendancePollingService.cs
// Background service polling máy ZKTeco mỗi 10 giây
// để phát hiện chấm công mới (dành cho máy Face Recognition
// vì OnAttTransactionEx không hoạt động với dòng máy này)
// Hỗ trợ Auto-Reconnect khi mất kết nối
// =====================================================

namespace ZKFaceAPI.Services;
using Microsoft.Extensions.Caching.Memory;


public class AttendancePollingService : BackgroundService
{
    private readonly ZKService _zkService;
    private readonly AttendanceNotificationService _notiService;
    private readonly ILogger<AttendancePollingService> _logger;
    private readonly IConfiguration _config;
    private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;

    // Lưu thời điểm chấm công cuối cùng đã xử lý để tránh bắn Noti trùng lặp
    private DateTime _lastCheckedTime = DateTime.Now.AddMinutes(-1);

    // Polling dự phòng mỗi 60 giây (tránh chiếm giữ lock COM liên tục làm nghẽn thiết bị)
    private const int PollIntervalSeconds = 60;

    // Thử reconnect mỗi 30 giây khi mất kết nối (tránh spam)
    private const int ReconnectIntervalSeconds = 30;
    private DateTime _lastReconnectAttempt = DateTime.MinValue;

    private static readonly string LogPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");

    public AttendancePollingService(
        ZKService zkService,
        AttendanceNotificationService notiService,
        ILogger<AttendancePollingService> logger,
        IConfiguration config,
        Microsoft.Extensions.Caching.Memory.IMemoryCache cache)
    {
        _zkService = zkService;
        _notiService = notiService;
        _logger = logger;
        _config = config;
        _cache = cache;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        WriteLog($"[POLLING] Attendance Polling Service da khoi dong. Interval: {PollIntervalSeconds}s | Auto-Reconnect: {ReconnectIntervalSeconds}s");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(ReconnectIntervalSeconds), stoppingToken);

                // ---- AUTO-RECONNECT ----
                // Chỉ chạy reconnect khi mất kết nối.
                // Tuyệt đối KHÔNG chạy GetAttendanceLogs() định kỳ vì thiết bị đã có OnRealtimeAttendance (RegEvent)
                // và Cloud ADMS đẩy realtime. Việc quét 136.000 log định kỳ qua COM SDK gây nghẽn luồng và deadlock thiết bị.
                if (!_zkService.IsConnected)
                {
                    await TryAutoReconnectAsync();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                WriteLog($"[POLLING-ERROR] {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        WriteLog("[POLLING] Attendance Polling Service da dung.");
    }

    /// <summary>
    /// Tự động kết nối lại thiết bị ZKTeco từ config (mỗi 30 giây)
    /// </summary>
    private async Task TryAutoReconnectAsync()
    {
        var now = DateTime.Now;
        if ((now - _lastReconnectAttempt).TotalSeconds < ReconnectIntervalSeconds)
            return; // Chưa đủ thời gian cooldown

        _lastReconnectAttempt = now;

        var devices = _config.GetSection("ZKDevices").Get<List<ZKFaceAPI.Models.ZKDeviceConfig>>();

        if (devices == null || devices.Count == 0)
        {
            _logger.LogWarning("[AUTO-RECONNECT] Không tìm thấy mảng ZKDevices trong appsettings.json");
            return;
        }

        WriteLog($"[AUTO-RECONNECT] Đang thử kết nối lại {devices.Count} thiết bị...");

        try
        {
            var result = await Task.Run(() => _zkService.ConnectAll(devices));

            if (result.Success)
            {
                // Reset mốc thời gian về hiện tại sau khi reconnect
                // để tránh bắn noti hàng loạt cho các scan cũ trong quá khứ
                _lastCheckedTime = DateTime.Now;
                WriteLog($"[AUTO-RECONNECT] KẾT NỐI LẠI THÀNH CÔNG: {result.Message}");
            }
            else
            {
                WriteLog($"[AUTO-RECONNECT] KẾT NỐI LẠI THẤT BẠI: {result.Message}");
            }
        }
        catch (Exception ex)
        {
            WriteLog($"[AUTO-RECONNECT] Lỗi khi thử kết nối lại: {ex.Message}");
        }
    }

    private void WriteLog(string msg)
    {
        string line = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] {msg}";
        _logger.LogInformation(msg);
        try { System.IO.File.AppendAllText(LogPath, line + "\n"); } catch { }
    }
}
