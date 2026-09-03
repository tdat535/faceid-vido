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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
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
    }
}
