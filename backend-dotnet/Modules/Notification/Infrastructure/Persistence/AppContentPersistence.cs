using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Infrastructure.Persistence;

internal sealed class OnboardingSlideConfiguration : IEntityTypeConfiguration<OnboardingSlide>
{
    public void Configure(EntityTypeBuilder<OnboardingSlide> builder)
    {
        builder.ToTable("OnboardingSlides");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(16);
        builder.Property(s => s.ImageObjectKey).HasMaxLength(256);
        builder.Property(s => s.Badge).HasMaxLength(OnboardingSlide.MaxBadgeLength);
        builder.Property(s => s.Title).HasMaxLength(OnboardingSlide.MaxTitleLength);
        builder.Property(s => s.Description).HasMaxLength(OnboardingSlide.MaxDescriptionLength);
        builder.HasIndex(s => new { s.IsActive, s.SortOrder });
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PopupCampaignConfiguration : IEntityTypeConfiguration<PopupCampaign>
{
    public void Configure(EntityTypeBuilder<PopupCampaign> builder)
    {
        builder.ToTable("PopupCampaigns");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.Name).HasMaxLength(PopupCampaign.MaxNameLength);
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20).HasDefaultValue(PopupKind.Graphic);
        builder.Property(p => p.ImageObjectKey).HasMaxLength(256).IsRequired(false);
        builder.Property(p => p.QuestionsJson).HasColumnType("text").IsRequired(false);
        builder.Property(p => p.TargetAudience).HasConversion<string>().HasMaxLength(24);
        builder.Property(p => p.TargetUserIdsCsv).HasMaxLength(14_000);
        builder.Property(p => p.Title).HasMaxLength(PopupCampaign.MaxTitleLength);
        builder.Property(p => p.Body).HasMaxLength(PopupCampaign.MaxBodyLength);
        builder.Property(p => p.CtaLabel).HasMaxLength(PopupCampaign.MaxCtaLabelLength);
        builder.Property(p => p.CtaRoute).HasMaxLength(PopupCampaign.MaxCtaRouteLength);
        builder.Ignore(p => p.TargetUserIds);
        builder.HasMany(p => p.Dismissals).WithOne().HasForeignKey(d => d.PopupCampaignId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Dismissals).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(p => p.Responses).WithOne().HasForeignKey(r => r.PopupCampaignId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Responses).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(p => new { p.IsActive, p.CreatedAtUtc });
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PopupDismissalConfiguration : IEntityTypeConfiguration<PopupDismissal>
{
    public void Configure(EntityTypeBuilder<PopupDismissal> builder)
    {
        builder.ToTable("PopupDismissals");
        builder.HasKey(d => new { d.PopupCampaignId, d.UserId });
        builder.Property(d => d.PopupCampaignId).HasMaxLength(16);
        builder.Property(d => d.UserId).HasMaxLength(64);
        builder.HasIndex(d => d.UserId);
    }
}

internal sealed class PopupResponseConfiguration : IEntityTypeConfiguration<PopupResponse>
{
    public void Configure(EntityTypeBuilder<PopupResponse> builder)
    {
        builder.ToTable("PopupResponses");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasMaxLength(16);
        builder.Property(r => r.PopupCampaignId).HasMaxLength(16);
        builder.Property(r => r.UserId).HasMaxLength(64);
        builder.Property(r => r.UserRole).HasMaxLength(24);
        builder.Property(r => r.AnswersJson).HasColumnType("text");
        builder.HasIndex(r => new { r.PopupCampaignId, r.UserId }).IsUnique();
        builder.HasIndex(r => new { r.PopupCampaignId, r.SubmittedAtUtc });
    }
}

internal sealed class AppContentRepository(TailorFitDbContext db) : IAppContentRepository
{
    public async Task<IReadOnlyList<OnboardingSlide>> ListOnboardingSlidesAsync(bool activeOnly, CancellationToken ct = default)
    {
        var query = db.Set<OnboardingSlide>().AsNoTracking();
        if (activeOnly) query = query.Where(s => s.IsActive);
        return await query.OrderBy(s => s.SortOrder).ThenBy(s => s.CreatedAtUtc).ToListAsync(ct);
    }

    public Task<OnboardingSlide?> FindSlideAsync(string slideId, CancellationToken ct = default) =>
        db.Set<OnboardingSlide>().FirstOrDefaultAsync(s => s.Id == slideId, ct);

    public void AddSlide(OnboardingSlide slide) => db.Set<OnboardingSlide>().Add(slide);

    public void RemoveSlide(OnboardingSlide slide) => db.Set<OnboardingSlide>().Remove(slide);

    public async Task<IReadOnlyList<PopupCampaign>> ListPopupsAsync(bool activeOnly, CancellationToken ct = default)
    {
        var query = db.Set<PopupCampaign>().AsNoTracking();
        if (activeOnly) query = query.Where(p => p.IsActive);
        return await query.OrderByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<string, int>> CountDismissalsAsync(IReadOnlyCollection<string> popupIds, CancellationToken ct = default)
    {
        if (popupIds.Count == 0) return new Dictionary<string, int>();
        return await db.Set<PopupDismissal>().AsNoTracking()
            .Where(d => popupIds.Contains(d.PopupCampaignId))
            .GroupBy(d => d.PopupCampaignId)
            .Select(g => new { PopupId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PopupId, x => x.Count, StringComparer.Ordinal, ct);
    }

    public async Task<IReadOnlyDictionary<string, int>> CountResponsesAsync(IReadOnlyCollection<string> popupIds, CancellationToken ct = default)
    {
        if (popupIds.Count == 0) return new Dictionary<string, int>();
        return await db.Set<PopupResponse>().AsNoTracking()
            .Where(r => popupIds.Contains(r.PopupCampaignId))
            .GroupBy(r => r.PopupCampaignId)
            .Select(g => new { PopupId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PopupId, x => x.Count, StringComparer.Ordinal, ct);
    }

    public async Task<IReadOnlySet<string>> ListDismissedPopupIdsAsync(string userId, CancellationToken ct = default)
    {
        var ids = await db.Set<PopupDismissal>().AsNoTracking()
            .Where(d => d.UserId == userId)
            .Select(d => d.PopupCampaignId)
            .ToListAsync(ct);
        return ids.ToHashSet(StringComparer.Ordinal);
    }

    public Task<PopupCampaign?> FindPopupAsync(string popupId, CancellationToken ct = default) =>
        db.Set<PopupCampaign>().FirstOrDefaultAsync(p => p.Id == popupId, ct);

    public void AddPopup(PopupCampaign popup) => db.Set<PopupCampaign>().Add(popup);

    public void RemovePopup(PopupCampaign popup) => db.Set<PopupCampaign>().Remove(popup);

    public Task<bool> HasDismissedAsync(string popupId, string userId, CancellationToken ct = default) =>
        db.Set<PopupDismissal>().AsNoTracking()
            .AnyAsync(d => d.PopupCampaignId == popupId && d.UserId == userId, ct);

    public void AddDismissal(PopupDismissal dismissal) => db.Set<PopupDismissal>().Add(dismissal);

    public Task<bool> HasRespondedAsync(string popupId, string userId, CancellationToken ct = default) =>
        db.Set<PopupResponse>().AsNoTracking()
            .AnyAsync(r => r.PopupCampaignId == popupId && r.UserId == userId, ct);

    public async Task<IReadOnlyList<PopupResponse>> ListResponsesAsync(string popupId, CancellationToken ct = default) =>
        await db.Set<PopupResponse>().AsNoTracking()
            .Where(r => r.PopupCampaignId == popupId)
            .OrderByDescending(r => r.SubmittedAtUtc)
            .ToListAsync(ct);

    public void AddResponse(PopupResponse response) => db.Set<PopupResponse>().Add(response);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
