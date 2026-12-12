// =====================================================
// Models/EmployeeEntity.cs — Mapping bảng `employees` MySQL
// Bảng độc lập hoàn toàn với bảng `users` (sinh viên)
// =====================================================

using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZKFaceAPI.Models;

[Table("employees")]
public class EmployeeEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("id")]
    public int Id { get; set; }

    /// <summary>Mã PIN trên máy chấm công ZKTeco</summary>
    [Column("pin")]
    [MaxLength(30)]
    [Required]
    public string Pin { get; set; } = "";

    /// <summary>Họ và tên cán bộ / giảng viên</summary>
    [Column("name")]
    [MaxLength(100)]
    [Required]
    public string Name { get; set; } = "";

    /// <summary>Phòng ban (Kế Toán, Bảo Vệ, Tạp Vụ, IT, GV Cơ Hữu...)</summary>
    [Column("department")]
    [MaxLength(100)]
    [Required]
    public string Department { get; set; } = "Chung";

    /// <summary>Chức vụ / Chức danh</summary>
    [Column("title")]
    [MaxLength(100)]
    public string? Title { get; set; }

    /// <summary>
    /// Loại ca làm việc:
    /// - Standard: 7h30 - 17h00 (Vào 1 - Ra 1 = 1 công)
    /// - TapVu: Bắt buộc chấm 4 lần (Vào 1, Ra 1, Vào 2, Ra 2 = 1 công)
    /// - BaoVe: Ca 24h (6h hôm nay đến 6h hôm sau = 1 ca công)
    /// </summary>
    [Column("schedule_type")]
    [MaxLength(50)]
    public string ScheduleType { get; set; } = "Standard";

    [Column("enabled")]
    public bool Enabled { get; set; } = true;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
