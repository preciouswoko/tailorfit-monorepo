using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Domain;
using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class AuditFixesTests
{
    [Fact]
    public void PageRequest_clamps_huge_page_numbers_without_integer_overflow()
    {
        var req = new PageRequest(50_000_000, 50);
        Assert.True(req.Skip >= 0);

        var max = new PageRequest(int.MaxValue, PageRequest.MaxPageSize);
        Assert.True(max.Skip >= 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(PageRequest.MaxPageSize)]
    public void PageRequest_accepts_every_page_size_including_one(int pageSize)
    {
        var first = new PageRequest(1, pageSize);
        Assert.Equal(0, first.Skip);
        Assert.Equal(pageSize, first.PageSize);

        var huge = new PageRequest(int.MaxValue, pageSize);
        Assert.True(huge.Skip >= 0);
    }

    [Fact]
    public void BlacklistEntry_accepts_valid_emails_up_to_254_characters()
    {
        var local = new string('a', 64);
        var domain = $"{new string('b', 60)}.{new string('c', 60)}.example.com";
        var email = $"{local}@{domain}";
        Assert.InRange(email.Length, 121, 254);

        var (entry, error) = BlacklistEntry.Create(
            BlacklistKind.Email, email, "Fraudulent account", null, "admin-1", DateTimeOffset.UtcNow);

        Assert.Null(error);
        Assert.NotNull(entry);
        Assert.Equal(email, entry!.Value);
    }

    [Fact]
    public void ScanJob_FailDispatch_does_not_overwrite_a_Completed_scan()
    {
        var scan = ScanJob.Start("user-1", 175, 70);
        scan.MarkProcessing(DateTimeOffset.UtcNow);
        scan.Complete(ScanStatus.Completed, true, "height_ratio_estimate", null, "{}", null);

        var failed = scan.FailDispatch("Worker dispatch returned 500");

        Assert.False(failed);
        Assert.Equal(ScanStatus.Completed, scan.Status);
    }

    [Fact]
    public void Payout_MarkFailed_allows_reversal_from_Paid_only_when_explicitly_enabled()
    {
        var now = DateTimeOffset.UtcNow;
        var payout = Payout.ForTailor("ORD-1", "tailor-1", 50_000, "NGN", now);
        payout.StartSending("BA-1", "RCP_1", now);
        Assert.True(payout.MarkPaid("TRF_1", now));

        Assert.False(payout.MarkFailed("Generic failure", now));
        Assert.Equal(PayoutStatus.Paid, payout.Status);

        Assert.True(payout.MarkFailed("Paystack reported the transfer as reversed.", now, allowFromPaid: true));
        Assert.Equal(PayoutStatus.Failed, payout.Status);
    }

    [Fact]
    public void DeliveryLeg_Reassign_rejects_already_dropped_off_trip()
    {
        var now = DateTimeOffset.UtcNow;
        var leg = DeliveryLeg.Plan(
            new LegPlan("ORD-1", LegKind.Delivery, 6.5, 3.3, "VI", 6.6, 3.4, "Ikeja", 5000, 200_000, 9000, "NGN"),
            now);
        var offer = leg.Offer("RDR-1", "rider-1", now);
        Assert.Null(leg.Accept(offer.Id, "rider-1", now));
        Assert.Equal(HandoverResult.Verified, leg.RecordHandover(HandoverStage.Pickup, "rider-1", leg.PickupCode, null, 6.5, 3.3, now, true).Result);
        Assert.Equal(HandoverResult.Verified, leg.RecordHandover(HandoverStage.Dropoff, "rider-1", leg.DropoffCode, null, 6.6, 3.4, now, true).Result);

        Assert.Throws<InvalidOperationException>(() => leg.Reassign("RDR-2", "rider-2", now));
    }

    [Fact]
    public void DeviceToken_Reassign_transfers_token_to_new_user()
    {
        var token = DeviceToken.Register("user-a", "fcm-token-1", "android");
        token.Reassign("user-b", "ios");

        Assert.Equal("user-b", token.UserId);
        Assert.Equal("ios", token.Platform);
    }
}
