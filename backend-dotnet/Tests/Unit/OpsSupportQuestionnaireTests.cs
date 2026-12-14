using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T35: Rider disputes, pop-up questionnaires, and admin-assisted tailor uploads.</summary>
public class OpsSupportQuestionnaireTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Assigned_rider_can_raise_dispute_with_reason_while_unassigned_rider_is_refused()
    {
        var order = OrderTransitionTests.Place("Agbada", 60_000_00, pickup: true);
        Assert.Null(order.Apply(OrderStatus.Accepted, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Paid, OrderActor.System, null, null, Now));
        Assert.Null(order.Apply(OrderStatus.MaterialPickup, OrderActor.System, null, null, Now));

        // Unassigned rider cannot dispute.
        var notParticipant = order.Apply(OrderStatus.Disputed, OrderActor.Rider, "other-rider", "Damaged bag", Now);
        Assert.Equal(OrderRefusalKind.NotParticipant, notParticipant!.Kind);

        order.AddRider("rdr-1", Now);

        // Assigned rider must provide a reason.
        var noReason = order.Apply(OrderStatus.Disputed, OrderActor.Rider, "rdr-1", "  ", Now);
        Assert.Equal(OrderRefusalKind.Invalid, noReason!.Kind);

        // Assigned rider with a reason succeeds.
        Assert.Null(order.Apply(OrderStatus.Disputed, OrderActor.Rider, "rdr-1", "Customer refused handover at gate", Now));
        Assert.Equal(OrderStatus.Disputed, order.Status);
        Assert.Equal(OrderStatus.MaterialPickup, order.StatusBeforeDispute);
    }

    [Fact]
    public void Questionnaire_popup_allows_no_image_validates_questions_and_answers()
    {
        var questions = new List<PopupQuestion>
        {
            new("q1", "How did you hear about TailorFit?", PopupQuestionKind.SingleChoice, ["Instagram", "Friend", "Search"], true),
            new("q2", "Which features do you use?", PopupQuestionKind.MultipleChoice, ["Quick Scan", "Custom Requests", "Delivery"], true),
            new("q3", "Rate your experience", PopupQuestionKind.Rating, [], true),
            new("q4", "Any feedback?", PopupQuestionKind.Text, [], false),
        };

        // Missing questions rejected.
        var (emptyQ, errEmpty) = PopupCampaign.Create(
            "Empty Survey", null, "All", null, "Survey", null, null, null, null, null, true, Now,
            kind: "Questionnaire", questions: []);
        Assert.Null(emptyQ);
        Assert.Contains("questions", errEmpty!, StringComparison.OrdinalIgnoreCase);

        // Valid questionnaire without banner image succeeds.
        var (survey, err) = PopupCampaign.Create(
            "Launch Survey", null, "Customer", null, "Quick 1-minute survey", "Tell us how to improve.",
            "Submit", null, null, null, true, Now,
            kind: "Questionnaire", questions: questions);
        Assert.Null(err);
        Assert.NotNull(survey);
        Assert.Equal(PopupKind.Questionnaire, survey!.Kind);
        Assert.Null(survey.ImageObjectKey);
        Assert.Equal(4, survey.ParsedQuestions().Count);

        // Missing required answer fails.
        var (_, missingErr) = survey.ValidateAnswers([
            new PopupAnswer("q1", ["Instagram"], null, null),
        ]);
        Assert.NotNull(missingErr);

        // Out-of-range rating fails.
        var (_, badRating) = survey.ValidateAnswers([
            new PopupAnswer("q1", ["Instagram"], null, null),
            new PopupAnswer("q2", ["Quick Scan"], null, null),
            new PopupAnswer("q3", [], 6, null),
        ]);
        Assert.Contains("between 1 and 5", badRating!);

        // Valid answers succeed (optional q4 omitted).
        var (cleaned, okErr) = survey.ValidateAnswers([
            new PopupAnswer("q1", ["Instagram"], null, null),
            new PopupAnswer("q2", ["Quick Scan", "Delivery"], null, null),
            new PopupAnswer("q3", [], 5, null),
        ]);
        Assert.Null(okErr);
        Assert.Equal(3, cleaned.Count);
    }

    [Fact]
    public void Tailor_profile_allows_admin_kyc_upload_even_while_verified_but_blocks_tailor_self_edit()
    {
        var profile = TailorProfile.Create(
            "usr-t1",
            new TailorDetails(
                "Eko Stitches", null, new TailorAddress("12 Admiralty Way", "Lagos", "Lagos", "NG", null),
                new GeoPoint(6.44, 3.47), PriceBand.Standard, 7, new SocialHandles(null, null, null, null, null)),
            Now);
        profile.AddKycDocument(KycDocumentType.GovernmentId, "image/jpeg", Now);
        profile.AddKycDocument(KycDocumentType.BusinessRegistration, "image/jpeg", Now);
        profile.AddKycDocument(KycDocumentType.Portfolio, "image/jpeg", Now);
        profile.SubmitForVerification(Now);
        profile.Verify(Now);

        // Tailor cannot self-edit KYC while Verified.
        Assert.Throws<InvalidOperationException>(() =>
            profile.AddKycDocument(KycDocumentType.Portfolio, "image/png", Now));

        // Admin override succeeds.
        var doc = profile.AddKycDocument(KycDocumentType.Portfolio, "image/png", Now, allowAnyStatus: true);
        Assert.NotNull(doc);
        Assert.Equal(4, profile.KycDocuments.Count);

        var removed = profile.RemoveKycDocument(doc.Id, Now, allowAnyStatus: true);
        Assert.NotNull(removed);
        Assert.Equal(3, profile.KycDocuments.Count);
    }

    [Fact]
    public async Task Admin_tailor_uploads_records_audit_entries_for_photos_kyc_and_designs()
    {
        var profile = TailorProfile.Create(
            "usr-t2",
            new TailorDetails(
                "Abuja Atelier", null, new TailorAddress("10 Wuse II", "Abuja", "FCT", "NG", null),
                new GeoPoint(9.07, 7.48), PriceBand.Premium, 10, new SocialHandles(null, null, null, null, null)),
            Now);
        var profileRepo = new InMemoryTailorRepo(profile);
        var designRepo = new InMemoryDesignRepo();
        var storage = new FakeStorage();
        var audit = new RecordingAuditLog();
        var service = new AdminTailorUploads(
            profileRepo, designRepo, storage, new DesignMapper(storage), audit, TimeProvider.System);

        var photoRes = await service.RequestPhotoUploadAsync("adm-1", profile.Id, new PhotoUploadRequest("image/jpeg"));
        Assert.True(photoRes.IsSuccess);

        var kycRes = await service.RequestKycUploadAsync("adm-1", profile.Id, new KycUploadRequest("GovernmentId", "application/pdf"));
        Assert.True(kycRes.IsSuccess);

        var designRes = await service.CreateDesignAsync("adm-1", profile.Id, new SaveDesignRequest(
            "Royal Agbada", "Hand-embroidered silk", "Agbada", 150_000_00, 14, true));
        Assert.True(designRes.IsSuccess);

        var designPhotoRes = await service.RequestDesignPhotoUploadAsync(
            "adm-1", profile.Id, designRes.Value!.DesignId, new PhotoUploadRequest("image/png"));
        Assert.True(designPhotoRes.IsSuccess);

        var pubRes = await service.PublishDesignAsync("adm-1", profile.Id, designRes.Value.DesignId);
        Assert.True(pubRes.IsSuccess);
        Assert.Equal("Published", pubRes.Value!.Status);

        Assert.Equal(5, audit.Entries.Count);
        Assert.All(audit.Entries, e =>
        {
            Assert.Equal("adm-1", e.ActorUserId);
            Assert.Equal(AuditActions.TailorAdminUpload, e.Action);
            Assert.Equal(AuditSubjectTypes.Tailor, e.SubjectType);
            Assert.Equal(profile.Id, e.SubjectId);
        });
    }

    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<(string ActorUserId, string Action, string SubjectType, string SubjectId, string? Details)> Entries { get; } = [];

        public Task RecordAsync(
            string actorUserId, string action, string subjectType, string subjectId, string? details, CancellationToken ct = default)
        {
            Entries.Add((actorUserId, action, subjectType, subjectId, details));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) => $"https://r2.test/put/{objectKey}";
        public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 60) => $"https://r2.test/get/{objectKey}";
        public Task<bool> ExistsAsync(string objectKey, CancellationToken ct = default) => Task.FromResult(true);
        public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct = default) => Task.FromResult(objectKeys.Count);
    }

    private sealed class InMemoryTailorRepo(TailorProfile profile) : ITailorProfileRepository
    {
        public Task<TailorProfile?> FindByUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(profile.UserId == userId ? profile : null);
        public Task<TailorProfile?> FindAsync(string tailorId, CancellationToken ct = default) =>
            Task.FromResult(profile.Id == tailorId ? profile : null);
        public Task<(IReadOnlyList<TailorProfile> Items, int Total)> SearchAsync(TailorSearch search, CancellationToken ct = default) =>
            Task.FromResult(((IReadOnlyList<TailorProfile>)[], 0));
        public void Add(TailorProfile p) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class InMemoryDesignRepo : IDesignRepository
    {
        private readonly List<Design> _items = [];
        public Task<Design?> FindOwnAsync(string tailorProfileId, string designId, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(d => d.TailorProfileId == tailorProfileId && d.Id == designId));
        public Task<(IReadOnlyList<Design> Items, int Total)> ListOwnAsync(
            string tailorProfileId, DesignStatus? status, PageRequest page, CancellationToken ct = default)
        {
            var matched = _items.Where(d => d.TailorProfileId == tailorProfileId && (status is null || d.Status == status)).ToList();
            return Task.FromResult(((IReadOnlyList<Design>)matched, matched.Count));
        }
        public Task<int> CountActiveAsync(string tailorProfileId, CancellationToken ct = default) =>
            Task.FromResult(_items.Count(d => d.TailorProfileId == tailorProfileId));
        public Task<(IReadOnlyList<DesignListing> Items, int Total)> SearchPublicAsync(DesignQuery query, CancellationToken ct = default) =>
            Task.FromResult(((IReadOnlyList<DesignListing>)[], 0));
        public Task<DesignListing?> FindPublicAsync(string designId, CancellationToken ct = default) =>
            Task.FromResult<DesignListing?>(null);
        public void Add(Design design) => _items.Add(design);
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }
}
