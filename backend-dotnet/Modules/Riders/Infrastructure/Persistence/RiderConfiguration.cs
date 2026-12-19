using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Infrastructure.Persistence;

internal sealed class RiderProfileConfiguration : IEntityTypeConfiguration<RiderProfile>
{
    public void Configure(EntityTypeBuilder<RiderProfile> builder)
    {
        builder.ToTable("RiderProfiles");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.UserId).IsUnique();
        builder.HasIndex(p => new { p.Status, p.CountryCode, p.City });

        builder.Property(p => p.PlateNumber).HasMaxLength(RiderDetails.MaxPlateNumberLength);
        builder.Property(p => p.LicenceNumber).HasMaxLength(RiderDetails.MaxLicenceNumberLength);
        builder.Property(p => p.City).HasMaxLength(RiderDetails.MaxCityLength);
        builder.Property(p => p.CountryCode).HasMaxLength(2);
        builder.Property(p => p.RejectionReason).HasMaxLength(RiderProfile.MaxRejectionReasonLength);
        builder.Property(p => p.VehicleType).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);

        // Every change touches UpdatedAtUtc, so this xmin check also serialises document limits and location pings.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasMany(p => p.Documents).WithOne().HasForeignKey(x => x.RiderProfileId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Documents).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(p => p.CanEditKyc);
        builder.Ignore(p => p.IsAwaitingReview);
        builder.Ignore(p => p.CanReject);
        builder.Ignore(p => p.NextPingAfterUtc);
    }
}

internal sealed class RiderDocumentConfiguration : IEntityTypeConfiguration<RiderDocument>
{
    public void Configure(EntityTypeBuilder<RiderDocument> builder)
    {
        builder.ToTable("RiderDocuments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ObjectKey).HasMaxLength(256);
        builder.Property(x => x.ContentType).HasMaxLength(64);
    }
}
