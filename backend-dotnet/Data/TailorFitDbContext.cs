using Microsoft.EntityFrameworkCore;
using TailorFit.Api.Models;

namespace TailorFit.Api.Data;

public class TailorFitDbContext : DbContext
{
    public TailorFitDbContext(DbContextOptions<TailorFitDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();
    public DbSet<ScanJob> ScanJobs => Set<ScanJob>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<NotificationRecord> Notifications => Set<NotificationRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<DeviceToken>().HasIndex(d => new { d.UserId, d.FcmToken }).IsUnique();
        modelBuilder.Entity<ScanJob>().HasIndex(s => s.UserId);
        modelBuilder.Entity<SupportTicket>().HasIndex(t => t.UserId);
        modelBuilder.Entity<NotificationRecord>().HasIndex(n => new { n.UserId, n.CreatedAtUtc });
    }
}
