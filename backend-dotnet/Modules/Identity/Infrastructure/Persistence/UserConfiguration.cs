using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.HasIndex(u => u.Email).IsUnique();
        builder.Property(u => u.PhoneNumber).HasMaxLength(16);
        builder.Property(u => u.Gender).HasConversion<string>().HasMaxLength(16);
        builder.Property(u => u.JobTitle).HasMaxLength(User.MaxJobTitleLength);
        builder.Property(u => u.Department).HasMaxLength(User.MaxDepartmentLength);
        builder.Property(u => u.ProfilePhotoObjectKey).HasMaxLength(User.MaxProfilePhotoKeyLength);
        builder.Property(u => u.AdminPermissions).HasMaxLength(500);
        builder.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter("\"PhoneNumber\" IS NOT NULL");
        builder.HasIndex(u => u.DeletionScheduledForUtc).HasFilter("\"DeletionScheduledForUtc\" IS NOT NULL AND \"DeletedAtUtc\" IS NULL");
        builder.Ignore(u => u.IsDeleted);
        builder.Ignore(u => u.IsDeletionPending);
        builder.Ignore(u => u.IsSuspended);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.FamilyId);
        builder.HasIndex(t => t.UserId);
        builder.Ignore(t => t.IsRevoked);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);

        // Postgres xmin as a concurrency token: two refreshes racing on one token cannot both rotate it.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("PasswordResetTokens");
        builder.HasKey(t => t.Id);
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> builder)
    {
        builder.ToTable("ConsentRecords");
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => new { c.UserId, c.Purpose });
        builder.Ignore(c => c.IsActive);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProfileChangeLogConfiguration : IEntityTypeConfiguration<ProfileChangeLog>
{
    public void Configure(EntityTypeBuilder<ProfileChangeLog> builder)
    {
        builder.ToTable("ProfileChangeLogs");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.FieldName).HasMaxLength(ProfileChangeLog.MaxFieldNameLength);
        builder.Property(c => c.OldValue).HasMaxLength(ProfileChangeLog.MaxValueLength);
        builder.Property(c => c.NewValue).HasMaxLength(ProfileChangeLog.MaxValueLength);
        builder.HasIndex(c => new { c.UserId, c.ChangedAtUtc });
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
