using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Support.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class DomainTests
{
    [Theory]
    [InlineData("customer", "Customer")]
    [InlineData("TAILOR", "Tailor")]
    [InlineData("Rider", "Rider")]
    public void Self_registerable_roles_are_matched_case_insensitively(string requested, string expected) =>
        Assert.Equal(expected, Roles.MatchSelfRegisterable(requested));

    [Theory]
    [InlineData("Admin")]
    [InlineData("")]
    [InlineData(null)]
    public void Admin_and_unknown_roles_cannot_self_register(string? requested) =>
        Assert.Null(Roles.MatchSelfRegisterable(requested));

    [Fact]
    public void User_email_is_normalized() =>
        Assert.Equal("ada@tailorfit.test", User.Create("  Ada@TailorFit.Test ", "Ada", Roles.Customer).Email);

    [Fact]
    public void New_scan_awaits_upload_as_an_estimate_with_photo_keys()
    {
        var scan = ScanJob.Start("USR-1", 175, null);

        Assert.Equal(ScanStatus.AwaitingUpload, scan.Status);
        Assert.True(scan.IsEstimate);
        Assert.Equal($"uploads/{scan.Id}/front.jpg", scan.FrontObjectKey);
        Assert.Equal($"uploads/{scan.Id}/side.jpg", scan.SideObjectKey);
    }

    [Theory]
    [InlineData(99.9, false)]
    [InlineData(100, true)]
    [InlineData(250, true)]
    [InlineData(250.1, false)]
    public void Scan_height_must_be_between_100_and_250_cm(double height, bool valid) =>
        Assert.Equal(valid, ScanJob.IsValidHeight(height));

    [Fact]
    public void Scan_cannot_be_dispatched_twice()
    {
        var scan = ScanJob.Start("USR-1", 175, null);
        scan.MarkProcessing(DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => scan.MarkProcessing(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Finalized_scan_rejects_a_replayed_completion()
    {
        var scan = ScanJob.Start("USR-1", 175, null);
        scan.MarkProcessing(DateTimeOffset.UtcNow);
        scan.Complete(ScanStatus.Completed, true, "height-ratio", null, "{}", null);

        Assert.True(scan.IsFinalized);
        Assert.NotNull(scan.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            scan.Complete(ScanStatus.Completed, true, "height-ratio", null, "{}", null));
    }

    [Fact]
    public void Resolving_a_ticket_records_action_and_note()
    {
        var ticket = SupportTicket.Open("USR-1", "Customer", null, "Tight shoulders", "Remake please");
        var now = DateTimeOffset.UtcNow;
        var refusal = ticket.Resolve("approvefreeremake", " Remake approved ", "ADM-1", now);

        Assert.Null(refusal);
        Assert.Equal(TicketStatus.Resolved, ticket.Status);
        Assert.Equal("ApproveFreeRemake: Remake approved", ticket.ResolutionNote);
        Assert.Equal("ADM-1", ticket.ResolvedByUserId);
        Assert.Equal(now, ticket.ResolvedAtUtc);
        Assert.Equal(TicketRefusalKind.AlreadyResolved, ticket.Resolve("GeneralResolve", "Again", "ADM-2", now)!.Kind);
        Assert.Equal("ADM-1", ticket.ResolvedByUserId);
    }

    [Theory]
    [InlineData("Teleport", "Done")]
    [InlineData(null, "Done")]
    [InlineData("GeneralResolve", "  ")]
    public void A_ticket_needs_a_known_action_and_a_note(string? action, string note)
    {
        var ticket = SupportTicket.Open("USR-1", "Customer", null, "Late", "Where is it?");

        var refusal = ticket.Resolve(action, note, "ADM-1", DateTimeOffset.UtcNow);

        Assert.Equal(TicketRefusalKind.Invalid, refusal!.Kind);
        Assert.Equal(TicketStatus.Open, ticket.Status);
    }
}
