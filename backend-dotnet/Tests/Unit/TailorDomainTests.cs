using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class TailorDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static TailorDetails Valid() => new(
        "Ngozi Couture", null, new TailorAddress("12 Broad Street", "Lagos", null, "NG", null),
        new GeoPoint(6.45, 3.39), PriceBand.Standard, 7, SocialHandles.None);

    [Fact]
    public void Valid_details_pass() => Assert.Null(Valid().Validate());

    [Theory]
    [InlineData("ng")]
    [InlineData("NGA")]
    [InlineData("")]
    public void Country_must_be_an_uppercase_two_letter_code(string code) =>
        Assert.NotNull((Valid() with { Address = Valid().Address with { CountryCode = code } }).Validate());

    [Theory]
    [InlineData(-90.1, 0)]
    [InlineData(0, 180.5)]
    public void Coordinates_must_be_on_earth(double lat, double lng) =>
        Assert.NotNull((Valid() with { Location = new GeoPoint(lat, lng) }).Validate());

    [Theory]
    [InlineData(0)]
    [InlineData(121)]
    public void Lead_time_is_one_to_120_days(int days) =>
        Assert.NotNull((Valid() with { LeadTimeDays = days }).Validate());

    [Fact]
    public void Social_handles_are_trimmed_and_lose_the_at_sign()
    {
        var social = SocialHandles.Normalize(" @ngozi.couture ", "", null, "@ngozi_c", " https://ngozi.example ");

        Assert.Equal(new SocialHandles("ngozi.couture", null, null, "ngozi_c", "https://ngozi.example"), social);
        Assert.Null(social.Validate());
    }

    [Theory]
    [InlineData("https://instagram.com/ngozi", null)]
    [InlineData("ngozi couture", null)]
    [InlineData(null, "ftp://ngozi.example")]
    [InlineData(null, "ngozi.example")]
    public void Social_handles_must_be_plain_handles_and_websites_must_be_links(string? instagram, string? website) =>
        Assert.NotNull((Valid() with { SocialHandles = SocialHandles.Normalize(instagram, null, null, null, website) }).Validate());

    [Fact]
    public void A_new_profile_is_a_draft_missing_id_and_portfolio()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);

        Assert.Equal(VerificationStatus.Draft, profile.Status);
        Assert.Equal([KycDocumentType.GovernmentId, KycDocumentType.Portfolio], profile.MissingKycDocuments());
        Assert.Throws<InvalidOperationException>(() => profile.SubmitForVerification(Now));
    }

    [Fact]
    public void Verification_runs_draft_pending_rejected_pending_verified()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);
        profile.AddKycDocument(KycDocumentType.GovernmentId, "application/pdf", Now);
        profile.AddKycDocument(KycDocumentType.Portfolio, "image/jpeg", Now);

        profile.SubmitForVerification(Now);
        Assert.False(profile.CanEditKyc);
        Assert.Throws<InvalidOperationException>(() => profile.AddKycDocument(KycDocumentType.Portfolio, "image/jpeg", Now));

        profile.Reject("  Blurred ID  ", Now.AddHours(1));
        Assert.Equal("Blurred ID", profile.RejectionReason);
        Assert.True(profile.CanEditKyc);

        profile.SubmitForVerification(Now.AddHours(2));
        Assert.Null(profile.RejectionReason);
        profile.Verify(Now.AddHours(3));

        Assert.Equal(VerificationStatus.Verified, profile.Status);
        Assert.Equal(Now.AddHours(3), profile.ReviewedAtUtc);
        Assert.Throws<InvalidOperationException>(() => profile.Verify(Now));

        // Verified tailors can be revoked back to Rejected, while already-Rejected profiles cannot be rejected again.
        profile.Reject("Revoked on audit", Now.AddHours(4));
        Assert.Equal(VerificationStatus.Rejected, profile.Status);
        Assert.Equal("Revoked on audit", profile.RejectionReason);
        Assert.Throws<InvalidOperationException>(() => profile.Reject("again", Now.AddHours(5)));
    }

    [Fact]
    public void A_verified_tailor_changing_name_or_address_goes_back_to_pending()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);
        profile.AddKycDocument(KycDocumentType.GovernmentId, "application/pdf", Now);
        profile.AddKycDocument(KycDocumentType.Portfolio, "image/jpeg", Now);
        profile.SubmitForVerification(Now);
        profile.Verify(Now);

        Assert.False(profile.UpdateDetails(Valid() with { Bio = "New bio", LeadTimeDays = 10 }, Now.AddDays(1)));
        Assert.Equal(VerificationStatus.Verified, profile.Status);

        Assert.True(profile.UpdateDetails(Valid() with { Address = Valid().Address with { City = "Abuja" } }, Now.AddDays(2)));
        Assert.Equal(VerificationStatus.Pending, profile.Status);
        Assert.Equal(Now.AddDays(2), profile.SubmittedAtUtc);
    }

    [Fact]
    public void Editing_a_draft_never_triggers_review()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);

        Assert.False(profile.UpdateDetails(Valid() with { BusinessName = "Renamed" }, Now));
        Assert.Equal(VerificationStatus.Draft, profile.Status);
    }

    [Fact]
    public void Document_limits_depend_on_type()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);

        for (var i = 0; i < 2; i++) profile.AddKycDocument(KycDocumentType.GovernmentId, "image/png", Now);
        for (var i = 0; i < 5; i++) profile.AddKycDocument(KycDocumentType.Portfolio, "image/png", Now);

        Assert.False(profile.HasRoomFor(KycDocumentType.GovernmentId));
        Assert.False(profile.HasRoomFor(KycDocumentType.Portfolio));
        Assert.True(profile.HasRoomFor(KycDocumentType.BusinessRegistration));
    }

    [Fact]
    public void Stored_files_use_separate_prefixes_for_photos_and_kyc()
    {
        var profile = TailorProfile.Create("USR-1", Valid(), Now);

        var photo = profile.AddPhoto("image/webp", Now);
        var document = profile.AddKycDocument(KycDocumentType.GovernmentId, "application/pdf", Now);

        Assert.Equal($"tailors/{profile.Id}/photos/{photo.Id}.webp", photo.ObjectKey);
        Assert.Equal($"kyc/{profile.Id}/{document.Id}.pdf", document.ObjectKey);
    }

    [Fact]
    public void Designs_allow_at_most_four_photos_and_one_optional_video()
    {
        var (details, error) = Design.Validate("Royal Agbada", "Hand embroidered", "Agbada", 85_000_00, 10, true);
        Assert.Null(error);
        var design = Design.Create("TLR-1", details!, Now);

        for (var i = 0; i < 4; i++)
        {
            Assert.True(design.CanAddPhoto);
            design.AddPhoto("image/jpeg", Now.AddMinutes(i));
        }

        Assert.Equal(4, Design.MaxPhotos);
        Assert.False(design.CanAddPhoto);
        Assert.False(design.HasVideo);

        design.Publish(Now.AddMinutes(5));
        var replaced1 = design.SetVideo("video/mp4", Now.AddMinutes(6));
        Assert.Null(replaced1);
        Assert.True(design.HasVideo);
        Assert.EndsWith(".mp4", design.VideoObjectKey);
        var firstKey = design.VideoObjectKey;

        var replaced2 = design.SetVideo("video/quicktime", Now.AddMinutes(7));
        Assert.Equal(firstKey, replaced2);
        Assert.EndsWith(".mov", design.VideoObjectKey);
        var secondKey = design.VideoObjectKey;

        var removed = design.RemoveVideo(Now.AddMinutes(8));
        Assert.Equal(secondKey, removed);
        Assert.False(design.HasVideo);
        Assert.Null(design.VideoObjectKey);
        Assert.Null(design.VideoContentType);
        // Video is optional; removing it does not unpublish the design.
        Assert.Equal(DesignStatus.Published, design.Status);
    }
}
