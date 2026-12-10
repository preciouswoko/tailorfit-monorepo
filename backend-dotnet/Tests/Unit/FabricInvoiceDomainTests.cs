using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class FabricInvoiceDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static FabricDamageInvoice Issue(long amount = 10_000_00, int dueInDays = 14) =>
        FabricDamageInvoice.Issue("ORD-1", "usr", PayeeRole.Rider, "LEG-1", amount, "NGN", " Lost on the way ", "2026-12-10", Now.AddDays(-30),
            "admin", dueInDays, Now).Invoice!;

    [Theory]
    [InlineData(0, 14, " reason")]
    [InlineData(-1, 14, "reason")]
    [InlineData(FabricDamageInvoice.MaxAmountMinor + 1, 14, "reason")]
    [InlineData(100, 0, "reason")]
    [InlineData(100, FabricDamageInvoice.MaxDueDays + 1, "reason")]
    [InlineData(100, 14, "  ")]
    public void Out_of_range_values_are_refused(long amount, int dueInDays, string reason)
    {
        var (invoice, error) = FabricDamageInvoice.Issue(
            "ORD-1", "usr", PayeeRole.Tailor, null, amount, "NGN", reason, "v1", Now, "admin", dueInDays, Now);
        Assert.Null(invoice);
        Assert.NotNull(error);
    }

    [Fact]
    public void An_invoice_is_due_after_its_days_and_keeps_the_agreement_it_was_issued_under()
    {
        var invoice = Issue();
        Assert.Equal((FabricInvoiceStatus.Unpaid, 10_000_00L, "Lost on the way"), (invoice.Status, invoice.OutstandingMinor, invoice.Reason));
        Assert.Equal(Now.AddDays(14), invoice.DueAtUtc);
        Assert.Equal(("2026-12-10", Now.AddDays(-30)), (invoice.AgreementVersion, invoice.AgreementAcceptedAtUtc));
        Assert.StartsWith("FDI-", invoice.Id);
    }

    [Fact]
    public void Payments_add_up_to_paid_and_never_go_beyond_what_is_owed()
    {
        var invoice = Issue();
        Assert.Null(invoice.RecordPayment(4_000_00, "T1", "admin", Now));
        Assert.Equal((FabricInvoiceStatus.Unpaid, 6_000_00L), (invoice.Status, invoice.OutstandingMinor));
        Assert.NotNull(invoice.RecordPayment(6_000_01, "T2", "admin", Now));
        Assert.NotNull(invoice.RecordPayment(0, "T2", "admin", Now));
        Assert.Null(invoice.RecordPayment(6_000_00, "T2", "admin", Now.AddHours(1)));
        Assert.Equal((FabricInvoiceStatus.Paid, 0L, "T2", (DateTimeOffset?)Now.AddHours(1)), (invoice.Status, invoice.OutstandingMinor, invoice.PaymentReference, invoice.SettledAtUtc));
        Assert.NotNull(invoice.RecordPayment(1, "T3", "admin", Now));
        Assert.NotNull(invoice.Waive("too late", "admin", Now));
    }

    [Fact]
    public void Waiving_cancels_what_is_left_and_ends_the_invoice()
    {
        var invoice = Issue();
        Assert.Null(invoice.RecordPayment(1_000_00, "T1", "admin", Now));
        Assert.Null(invoice.Waive("Customer withdrew the complaint", "admin", Now));
        Assert.Equal((FabricInvoiceStatus.Waived, 0L, 1_000_00L), (invoice.Status, invoice.OutstandingMinor, invoice.PaidMinor));
        Assert.NotNull(invoice.RecordPayment(1, "T2", "admin", Now));
    }
}
