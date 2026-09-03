// =====================================================
// Services/FaceSyncBackgroundService.cs
// =====================================================

using Microsoft.EntityFrameworkCore;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Services;

public class FaceSyncBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ZKService _zkService;
    private readonly ILogger<FaceSyncBackgroundService> _logger;

    public FaceSyncBackgroundService(IServiceProvider serviceProvider, ZKService zkService, ILogger<FaceSyncBackgroundService> logger)
    {
        _serviceProvider = serviceProvider;
        _zkService = zkService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[FACE-SYNC] Tiến trình đồng bộ khuôn mặt ngầm đã khởi động.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_zkService.IsConnected)
                {
                    await SyncFacesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[FACE-SYNC] Lỗi khi đồng bộ khuôn mặt ngầm.");
            }

            // Đợi 10 phút rồi quét lại một lần
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
    }

    private async Task SyncFacesAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Lấy danh sách 3000 users trực tiếp từ thiết bị ZKTeco
        var zkUsers = _zkService.GetAllUsers();
        if (zkUsers.Count == 0) return;

        // Lấy danh sách DB hiện tại để tra cứu
        var dbUsersDict = await db.Users.ToDictionaryAsync(u => u.Pin, stoppingToken);

        int updatedCount = 0;
        int addedCount = 0;

        _logger.LogInformation("[FACE-SYNC] Dang tai toan bo data khuon mat vao RAM SDK (khoang 10-30s)...");
        _zkService.LoadAllFacesToMemory();
        _logger.LogInformation("[FACE-SYNC] Da tai xong vao RAM. Bat dau quet DB...");

        foreach (var zkUser in zkUsers)
        {
            if (stoppingToken.IsCancellationRequested) break;

            if (string.IsNullOrWhiteSpace(zkUser.Pin)) continue;
            string cleanPin = zkUser.Pin.Replace("\0", "").Trim();
            if (string.IsNullOrEmpty(cleanPin)) continue;

            try
            {
                // Quét mặt trên máy (tốn 30ms)
                bool hasFace = _zkService.CheckUserFace(cleanPin);
                
                if (dbUsersDict.TryGetValue(cleanPin, out var dbUser))
                {
                    // WARNING: ZKTeco SDK cũ (2017) BỊ MÙ không thấy được khuôn mặt Visible Light (BioType 9).
                    // SDK luôn trả về hasFace = false đối với 99% người dùng chuẩn mới.
                    // DO ĐÓ, nếu Database đang là HasFace = true (do quét chấm công, hoặc import),
                    // TUYỆT ĐỐI KHÔNG ĐƯỢC phép đè lại thành false. Chỉ update nếu SDK tìm ra khuôn mặt (true).
                    if (hasFace && !dbUser.HasFace)
                    {
                        dbUser.HasFace = true;
                        updatedCount++;
                    }
                }
                else
                {
                    // Nếu user chưa tồn tại trong MySQL, tự động thêm mới vào!
                    var newUser = new UserEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Pin = cleanPin,
                        Name = string.IsNullOrEmpty(zkUser.Name) ? $"Hoc sinh {cleanPin}" : zkUser.Name,
                        Role = "Student",
                        Privilege = zkUser.Privilege,
                        Password = zkUser.Password ?? "",
                        CardNumber = zkUser.CardNumber ?? "",
                        Enabled = zkUser.Enabled,
                        HasFace = hasFace,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    db.Users.Add(newUser);
                    addedCount++;
                }
            }
            catch
            {
                // Bỏ qua nếu lỗi
            }

            // Nghỉ 10ms để không làm nghẽn máy
            await Task.Delay(10, stoppingToken);
        }

        if (updatedCount > 0 || addedCount > 0)
        {
            await db.SaveChangesAsync(stoppingToken);
            _logger.LogInformation($"[FACE-SYNC] Đồng bộ thành công: Thêm mới {addedCount} người, Cập nhật khuôn mặt cho {updatedCount} người.");
        }
    }
}
