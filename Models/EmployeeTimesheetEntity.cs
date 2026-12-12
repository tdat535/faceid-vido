// =====================================================
// Models/EmployeeTimesheetEntity.cs — Bảng lưu dữ liệu chấm công Cán bộ / GV
// Bảng độc lập trong MySQL, lưu trữ kết quả chấm công từng ngày
// =====================================================

using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ZKFaceAPI.Models;

[Table("employee_timesheets")]
public class EmployeeTimesheetEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("id")]
    public int Id { get; set; }

    [Column("employee_id")]
    public int EmployeeId { get; set; }

    [Column("pin")]
    [MaxLength(30)]
    [Required]
    public string Pin { get; set; } = "";

    [Column("name")]
    [MaxLength(100)]
    [Required]
    public string Name { get; set; } = "";

    [Column("department")]
    [MaxLength(100)]
    [Required]
    public string Department { get; set; } = "";

    [Column("schedule_type")]
    [MaxLength(50)]
    public string ScheduleType { get; set; } = "Standard";

    [Column("work_date", TypeName = "date")]
    public DateTime WorkDate { get; set; }

    [Column("day_of_week")]
    [MaxLength(20)]
    public string DayOfWeek { get; set; } = "";

    [Column("v1")]
    [MaxLength(10)]
    public string? V1 { get; set; }

    [Column("r1")]
    [MaxLength(10)]
    public string? R1 { get; set; }

    [Column("v2")]
    [MaxLength(10)]
    public string? V2 { get; set; }

    [Column("r2")]
    [MaxLength(10)]
    public string? R2 { get; set; }

    [Column("work_day")]
    public double WorkDay { get; set; } = 0.0;

    [Column("status")]
    [MaxLength(50)]
    public string Status { get; set; } = "Vang";

    [Column("status_text")]
    [MaxLength(100)]
    public string StatusText { get; set; } = "Vắng";

    [Column("punches")]
    public string? Punches { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
