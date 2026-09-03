// =====================================================
// Models/UserEntity.cs — Mapping bảng `users` MySQL
// =====================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZKFaceAPI.Models;

public enum SyncStatus
{
    Pending = 0,
    Success = 1,
    Failed = 2
}

[Table("users")]
public class UserEntity
{
    [Key]
    [Column("id")]
    [MaxLength(50)]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [Column("pin")]
    [MaxLength(24)]
    [Required]
    public string Pin { get; set; } = "";

    [Column("name")]
    [MaxLength(100)]
    [Required]
    public string Name { get; set; } = "";

    [Column("role")]
    [MaxLength(50)]
    public string Role { get; set; } = "Student";

    [Column("mssv")]
    [MaxLength(20)]
    public string? Mssv { get; set; }

    [Column("class_name")]
    [MaxLength(50)]
    public string? ClassName { get; set; }

    [Column("dob")]
    [MaxLength(20)]
    public string? Dob { get; set; }

    [Column("privilege")]
    public int Privilege { get; set; } = 0;

    [Column("password")]
    [MaxLength(50)]
    public string Password { get; set; } = "";

    [Column("card_number")]
    [MaxLength(50)]
    public string CardNumber { get; set; } = "";

    [Column("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>Ảnh khuôn mặt dạng Base64 Data URL — lưu dưới dạng LONGTEXT</summary>
    [Column("face_photo", TypeName = "LONGTEXT")]
    public string? FacePhoto { get; set; }

    [Column("has_face")]
    public bool HasFace { get; set; } = false;

    [Column("synced")]
    public bool Synced { get; set; } = false;

    [Column("sync_status")]
    public SyncStatus SyncStatus { get; set; } = SyncStatus.Pending;

    [Column("sync_error")]
    public string? SyncError { get; set; }

    [Column("last_sync_time")]
    public DateTime? LastSyncTime { get; set; }

    [Column("device_id")]
    [MaxLength(50)]
    public string? DeviceId { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
