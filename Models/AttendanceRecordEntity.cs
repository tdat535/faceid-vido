using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZKFaceAPI.Models;

[Table("attendance_records")]
public class AttendanceRecordEntity
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("pin")]
    [MaxLength(50)]
    public string Pin { get; set; } = "";

    [Column("timestamp")]
    public DateTime Timestamp { get; set; }

    [Column("in_out_mode")]
    public int InOutMode { get; set; }

    [Column("verify_mode")]
    public int VerifyMode { get; set; }

    [Column("device_ip")]
    [MaxLength(50)]
    public string? DeviceIp { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

