using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Infrastructure.Persistence;

internal sealed class TailorProfileConfiguration : IEntityTypeConfiguration<TailorProfile>
{
    public void Configure(EntityTypeBuilder<TailorProfile> builder)
    {
        builder.ToTable("TailorProfiles");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.UserId).IsUnique();
        builder.HasIndex(p => new { p.Status, p.CountryCode, p.City });
        builder.HasIndex(p => new { p.Status, p.Latitude, p.Longitude });

        builder.Property(p => p.BusinessName).HasMaxLength(TailorDetails.MaxBusinessNameLength);
        builder.Property(p => p.Bio).HasMaxLength(TailorDetails.MaxBioLength);
        builder.Property(p => p.BusinessPhone).HasMaxLength(TailorDetails.MaxBusinessPhoneLength);
        builder.Property(p => p.AddressLine).HasMaxLength(TailorDetails.MaxAddressFieldLength);
        builder.Property(p => p.City).HasMaxLength(TailorDetails.MaxAddressFieldLength);
        builder.Property(p => p.Region).HasMaxLength(TailorDetails.MaxAddressFieldLength);
        builder.Property(p => p.PostalCode).HasMaxLength(TailorDetails.MaxAddressFieldLength);
        builder.Property(p => p.CountryCode).HasMaxLength(2);
        builder.Property(p => p.InstagramHandle).HasMaxLength(SocialHandles.MaxHandleLength);
        builder.Property(p => p.TikTokHandle).HasMaxLength(SocialHandles.MaxHandleLength);
        builder.Property(p => p.FacebookHandle).HasMaxLength(SocialHandles.MaxHandleLength);
        builder.Property(p => p.XHandle).HasMaxLength(SocialHandles.MaxHandleLength);
        builder.Property(p => p.WebsiteUrl).HasMaxLength(SocialHandles.MaxWebsiteLength);
        builder.Property(p => p.RejectionReason).HasMaxLength(TailorProfile.MaxRejectionReasonLength);
        builder.Property(p => p.PriceBand).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);

        // Every change touches UpdatedAtUtc, so this xmin check also serialises photo and document limits.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasMany(p => p.Photos).WithOne().HasForeignKey(x => x.TailorProfileId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.KycDocuments).WithOne().HasForeignKey(x => x.TailorProfileId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Photos).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(p => p.KycDocuments).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(p => p.SocialHandles);
        builder.Ignore(p => p.CanEditKyc);
        builder.Ignore(p => p.CanAddPhoto);
        builder.Ignore(p => p.IsAwaitingReview);
        builder.Ignore(p => p.CanReject);
    }
}

internal sealed class TailorPhotoConfiguration : IEntityTypeConfiguration<TailorPhoto>
{
    public void Configure(EntityTypeBuilder<TailorPhoto> builder)
    {
        builder.ToTable("TailorPhotos");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ObjectKey).HasMaxLength(256);
        builder.Property(x => x.ContentType).HasMaxLength(64);
    }
}

internal sealed class KycDocumentConfiguration : IEntityTypeConfiguration<KycDocument>
{
    public void Configure(EntityTypeBuilder<KycDocument> builder)
    {
        builder.ToTable("KycDocuments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ObjectKey).HasMaxLength(256);
        builder.Property(x => x.ContentType).HasMaxLength(64);
    }
}
