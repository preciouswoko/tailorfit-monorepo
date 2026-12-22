using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Audit.Domain;

namespace TailorFit.Modules.Audit.Infrastructure.Persistence;

internal sealed class SystemErrorLogConfiguration : IEntityTypeConfiguration<SystemErrorLog>
{
    public void Configure(EntityTypeBuilder<SystemErrorLog> b)
    {
        b.ToTable("SystemErrorLogs");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id).HasMaxLength(32).IsRequired();
        b.Property(e => e.Source).HasMaxLength(SystemErrorLog.MaxSourceLength).IsRequired();
        b.Property(e => e.Severity).HasMaxLength(SystemErrorLog.MaxSeverityLength).IsRequired();
        b.Property(e => e.Method).HasMaxLength(SystemErrorLog.MaxMethodLength);
        b.Property(e => e.Route).HasMaxLength(SystemErrorLog.MaxRouteLength);
        b.Property(e => e.ErrorType).HasMaxLength(SystemErrorLog.MaxErrorTypeLength);
        b.Property(e => e.Message).HasMaxLength(SystemErrorLog.MaxMessageLength).IsRequired();
        b.Property(e => e.TraceId).HasMaxLength(SystemErrorLog.MaxTraceIdLength);
        b.Property(e => e.UserId).HasMaxLength(SystemErrorLog.MaxUserIdLength);
        b.Property(e => e.UserEmail).HasMaxLength(SystemErrorLog.MaxEmailLength);
        b.Property(e => e.UserRole).HasMaxLength(SystemErrorLog.MaxRoleLength);
        b.Property(e => e.Platform).HasMaxLength(SystemErrorLog.MaxPlatformLength);
        b.Property(e => e.AppVersion).HasMaxLength(SystemErrorLog.MaxAppVersionLength);
        b.Property(e => e.ResolvedByUserId).HasMaxLength(SystemErrorLog.MaxUserIdLength);

        b.HasIndex(e => e.OccurredAtUtc);
        b.HasIndex(e => e.UserEmail);
        b.HasIndex(e => e.StatusCode);
        b.HasIndex(e => e.ResolvedAtUtc);
    }
}
