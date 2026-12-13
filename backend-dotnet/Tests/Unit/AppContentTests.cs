using TailorFit.Modules.Notification.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T32: Onboarding image slide validation and targeted popup campaign rules.</summary>
public class AppContentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Onboarding_slide_allows_image_only_and_enforces_object_key_prefix()
    {
        var (badPrefix, err1) = OnboardingSlide.Create("content/popups/wrong.png", null, null, null, 0, true, Now);
        Assert.Null(badPrefix);
        Assert.Contains("imageObjectKey", err1!);

        var (traversal, err2) = OnboardingSlide.Create("content/onboarding/../secret.png", null, null, null, 0, true, Now);
        Assert.Null(traversal);
        Assert.Contains("imageObjectKey", err2!);

        // Pure image slide with blank text fields is valid.
        var (pureImage, err3) = OnboardingSlide.Create("content/onboarding/slide1.png", "  ", null, "", 2, true, Now);
        Assert.Null(err3);
        Assert.NotNull(pureImage);
        Assert.Null(pureImage!.Badge);
        Assert.Null(pureImage.Title);
        Assert.Null(pureImage.Description);
        Assert.Equal(2, pureImage.SortOrder);
    }

    [Fact]
    public void Popup_campaign_matches_all_roles_and_specific_users_within_schedule()
    {
        var (allPopup, err1) = PopupCampaign.Create(
            "Holiday Promo", "content/popups/promo.png", "All", null,
            "Festive Fitting", "Book early", "Explore", "/customer/find-tailor",
            Now.AddHours(-1), Now.AddHours(2), true, Now);
        Assert.Null(err1);
        Assert.True(allPopup!.AppliesTo("USR-1", "Customer", Now));
        Assert.True(allPopup.AppliesTo("USR-2", "Tailor", Now));
        Assert.True(allPopup.AppliesTo("USR-3", "Rider", Now));
        Assert.False(allPopup.AppliesTo("USR-1", "Customer", Now.AddHours(-2))); // Before startsAtUtc
        Assert.False(allPopup.AppliesTo("USR-1", "Customer", Now.AddHours(3)));  // After endsAtUtc

        var (tailorOnly, err2) = PopupCampaign.Create(
            "Tailor Note", "content/popups/t.png", "Tailor", null, null, null, null, null, null, null, true, Now);
        Assert.Null(err2);
        Assert.True(tailorOnly!.AppliesTo("USR-2", "Tailor", Now));
        Assert.False(tailorOnly.AppliesTo("USR-1", "Customer", Now));
        Assert.False(tailorOnly.AppliesTo("USR-3", "Rider", Now));

        var (specific, err3) = PopupCampaign.Create(
            "VIP Drop", "content/popups/vip.png", "SpecificUsers", ["USR-10", "USR-20"],
            null, null, null, null, null, null, true, Now);
        Assert.Null(err3);
        Assert.True(specific!.AppliesTo("USR-10", "Customer", Now));
        Assert.True(specific.AppliesTo("USR-20", "Tailor", Now));
        Assert.False(specific.AppliesTo("USR-99", "Customer", Now));
    }

    [Fact]
    public void Popup_campaign_validates_specific_users_dates_and_safe_cta_routes()
    {
        var (noUsers, err1) = PopupCampaign.Create(
            "VIP", "content/popups/vip.png", "SpecificUsers", [], null, null, null, null, null, null, true, Now);
        Assert.Null(noUsers);
        Assert.Contains("targetUserIds", err1!);

        var (badRoute, err2) = PopupCampaign.Create(
            "External", "content/popups/p.png", "All", null, null, null, "Go", "https://evil.example", null, null, true, Now);
        Assert.Null(badRoute);
        Assert.Contains("ctaRoute", err2!);

        var (protocolRelative, err3) = PopupCampaign.Create(
            "External", "content/popups/p.png", "All", null, null, null, "Go", "//evil.example", null, null, true, Now);
        Assert.Null(protocolRelative);
        Assert.Contains("ctaRoute", err3!);

        var (badDates, err4) = PopupCampaign.Create(
            "Dates", "content/popups/p.png", "All", null, null, null, null, null, Now.AddDays(2), Now.AddDays(1), true, Now);
        Assert.Null(badDates);
        Assert.Contains("endsAtUtc", err4!);
    }
}
