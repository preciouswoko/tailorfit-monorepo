using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Audit.Domain;

namespace TailorFit.Modules.Audit.Infrastructure.Persistence;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.ActorUserId).HasMaxLength(AuditEntry.MaxActorIdLength);
        builder.Property(e => e.Action).HasMaxLength(AuditEntry.MaxActionLength);
        builder.Property(e => e.SubjectType).HasMaxLength(AuditEntry.MaxSubjectTypeLength);
        builder.Property(e => e.SubjectId).HasMaxLength(AuditEntry.MaxSubjectIdLength);
        builder.Property(e => e.Details).HasMaxLength(AuditEntry.MaxDetailsLength);

        // The screen lists newest first, and every filter is optional.
        builder.HasIndex(e => e.CreatedAtUtc);
        builder.HasIndex(e => new { e.SubjectType, e.SubjectId });
        builder.HasIndex(e => e.ActorUserId);
        builder.HasIndex(e => e.Action);
    }
}
