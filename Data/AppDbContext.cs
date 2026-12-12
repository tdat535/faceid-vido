// =====================================================
// Data/AppDbContext.cs — Entity Framework DbContext
// =====================================================

using Microsoft.EntityFrameworkCore;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<SyncHistoryEntity> SyncHistories => Set<SyncHistoryEntity>();
    public DbSet<AttendanceRecordEntity> AttendanceRecords => Set<AttendanceRecordEntity>();
    public DbSet<EmployeeEntity> Employees => Set<EmployeeEntity>();
    public DbSet<EmployeeTimesheetEntity> EmployeeTimesheets => Set<EmployeeTimesheetEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmployeeTimesheetEntity>(e =>
        {
            e.HasIndex(x => new { x.EmployeeId, x.WorkDate }).IsUnique();
            e.HasIndex(x => x.WorkDate);
            e.HasIndex(x => x.Pin);
        });

        modelBuilder.Entity<EmployeeEntity>(e =>
        {
            e.HasIndex(x => x.Pin);
            e.HasIndex(x => x.Department);
        });

        modelBuilder.Entity<UserEntity>(e =>
        {
            e.HasIndex(u => u.Pin).IsUnique();
        });

        modelBuilder.Entity<SyncHistoryEntity>(e =>
        {
            e.HasIndex(h => h.Pin);
            e.HasIndex(h => h.DeviceId);
            e.HasIndex(h => h.CreatedAt);
        });

        modelBuilder.Entity<AttendanceRecordEntity>(e =>
        {
            e.HasIndex(r => new { r.Pin, r.Timestamp, r.DeviceIp }).IsUnique();
            e.HasIndex(r => r.Pin);
            e.HasIndex(r => r.Timestamp);
        });
    }
}
