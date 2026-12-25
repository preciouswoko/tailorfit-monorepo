using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Infrastructure.Persistence;

internal sealed class NotificationRecordConfiguration : IEntityTypeConfiguration<NotificationRecord>
{
    public void Configure(EntityTypeBuilder<NotificationRecord> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(n => n.Id);
        builder.HasIndex(n => new { n.UserId, n.CreatedAtUtc });
        builder.Property(n => n.OrderId).HasMaxLength(NotificationLink.MaxIdLength);
        builder.Property(n => n.TripId).HasMaxLength(NotificationLink.MaxIdLength);
    }
}

internal sealed class NotificationReadConfiguration : IEntityTypeConfiguration<NotificationRead>
{
    public void Configure(EntityTypeBuilder<NotificationRead> builder)
    {
        builder.ToTable("NotificationReads");
        builder.HasKey(r => new { r.NotificationId, r.UserId });
        builder.HasOne<NotificationRecord>()
            .WithMany()
            .HasForeignKey(r => r.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> builder)
    {
        builder.ToTable("DeviceTokens");
        builder.HasKey(d => d.Id);
        // One FCM token belongs to at most one signed-in user at a time (prevents cross-account push leaks on shared devices).
        builder.HasIndex(d => d.FcmToken).IsUnique();
        builder.HasIndex(d => d.UserId);
        builder.Property(d => d.SoundEnabled).HasDefaultValue(true).HasSentinel(true);
    }
}
