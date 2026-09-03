// =====================================================
// Models/SyncHistoryEntity.cs — Mapping bảng `sync_history` MySQL
// =====================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZKFaceAPI.Models;

[Table("sync_history")]
public class SyncHistoryEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("id")]
    public long Id { get; set; }

    [Column("pin")]
    [MaxLength(24)]
    [Required]
    public string Pin { get; set; } = "";

    [Column("user_name")]
    [MaxLength(100)]
    public string? UserName { get; set; }

    [Column("device_id")]
    [MaxLength(50)]
    public string? DeviceId { get; set; }

    [Column("status")]
    public SyncStatus Status { get; set; } = SyncStatus.Pending;

    [Column("error_code")]
    public int ErrorCode { get; set; } = 0;

    [Column("sdk_message")]
    [MaxLength(255)]
    public string? SdkMessage { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
