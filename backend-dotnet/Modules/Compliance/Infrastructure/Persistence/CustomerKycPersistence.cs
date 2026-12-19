using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Domain;

namespace TailorFit.Modules.Compliance.Infrastructure.Persistence;

internal sealed class CustomerKycConfiguration : IEntityTypeConfiguration<CustomerKyc>
{
    public void Configure(EntityTypeBuilder<CustomerKyc> builder)
    {
        builder.ToTable("CustomerKycs");
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).HasMaxLength(32);
        builder.Property(k => k.UserId).HasMaxLength(64);
        builder.Property(k => k.IdType).HasConversion<string>().HasMaxLength(20);
        builder.Property(k => k.IdNumber).HasMaxLength(ComplianceValues.MaxIdNumberLength);
        builder.Property(k => k.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(k => k.RejectionReason).HasMaxLength(CustomerKyc.MaxReasonLength);
        builder.Property(k => k.ReviewNotes).HasMaxLength(CustomerKyc.MaxNotesLength);
        builder.Property(k => k.ReviewedBy).HasMaxLength(64);
        builder.Ignore(k => k.CanEditDetails);
        builder.Ignore(k => k.CanEditDocuments);
        builder.Ignore(k => k.IsAwaitingReview);
        builder.Ignore(k => k.CanReject);

        builder.HasMany(k => k.Documents)
            .WithOne()
            .HasForeignKey(d => d.CustomerKycId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(k => k.Documents).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(k => k.UserId).IsUnique();
        builder.HasIndex(k => new { k.Status, k.SubmittedAtUtc });
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class CustomerKycDocumentConfiguration : IEntityTypeConfiguration<CustomerKycDocument>
{
    public void Configure(EntityTypeBuilder<CustomerKycDocument> builder)
    {
        builder.ToTable("CustomerKycDocuments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasMaxLength(32);
        builder.Property(d => d.CustomerKycId).HasMaxLength(32);
        builder.Property(d => d.Type).HasConversion<string>().HasMaxLength(24);
        builder.Property(d => d.ObjectKey).HasMaxLength(256);
        builder.Property(d => d.ContentType).HasMaxLength(64);

        builder.HasIndex(d => new { d.CustomerKycId, d.Type });
    }
}

internal sealed class KycConfirmationAttachmentConfiguration : IEntityTypeConfiguration<KycConfirmationAttachment>
{
    public void Configure(EntityTypeBuilder<KycConfirmationAttachment> builder)
    {
        builder.ToTable("KycConfirmationAttachments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasMaxLength(32);
        builder.Property(a => a.SubjectType).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.SubjectId).HasMaxLength(KycConfirmationRules.MaxSubjectIdLength);
        builder.Property(a => a.ObjectKey).HasMaxLength(256);
        builder.Property(a => a.FileName).HasMaxLength(KycConfirmationRules.MaxFileNameLength);
        builder.Property(a => a.ContentType).HasMaxLength(64);
        builder.Property(a => a.Note).HasMaxLength(KycConfirmationRules.MaxNoteLength);
        builder.Property(a => a.UploadedBy).HasMaxLength(64);

        builder.HasIndex(a => new { a.SubjectType, a.SubjectId, a.CreatedAtUtc });
    }
}

internal sealed class CustomerKycRepository(TailorFitDbContext db) : ICustomerKycRepository
{
    private DbSet<CustomerKyc> Kycs => db.Set<CustomerKyc>();

    public Task<CustomerKyc?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        Kycs.Include(k => k.Documents).FirstOrDefaultAsync(k => k.UserId == userId, ct);

    public Task<CustomerKyc?> FindAsync(string kycId, CancellationToken ct = default) =>
        Kycs.Include(k => k.Documents).FirstOrDefaultAsync(k => k.Id == kycId, ct);

    public async Task<PagedResponse<CustomerKyc>> ListByStatusAsync(CustomerKycStatus status, PageRequest page, CancellationToken ct = default)
    {
        var query = Kycs.AsNoTracking().Include(k => k.Documents).Where(k => k.Status == status);
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(k => k.SubmittedAtUtc ?? k.UpdatedAtUtc)
            .ThenBy(k => k.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);
        return new PagedResponse<CustomerKyc>(items, page.Page, page.PageSize, total);
    }

    public void Add(CustomerKyc kyc) => Kycs.Add(kyc);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);
}

internal sealed class KycConfirmationAttachmentRepository(TailorFitDbContext db) : IKycConfirmationAttachmentRepository
{
    private DbSet<KycConfirmationAttachment> Attachments => db.Set<KycConfirmationAttachment>();

    public async Task<IReadOnlyList<KycConfirmationAttachment>> ListAsync(
        KycConfirmationSubjectType subjectType, string subjectId, CancellationToken ct = default) =>
        await Attachments.AsNoTracking()
            .Where(a => a.SubjectType == subjectType && a.SubjectId == subjectId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .ToListAsync(ct);

    public Task<KycConfirmationAttachment?> FindAsync(string attachmentId, CancellationToken ct = default) =>
        Attachments.FirstOrDefaultAsync(a => a.Id == attachmentId, ct);

    public void Add(KycConfirmationAttachment attachment) => Attachments.Add(attachment);

    public void Remove(KycConfirmationAttachment attachment) => Attachments.Remove(attachment);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);
}
