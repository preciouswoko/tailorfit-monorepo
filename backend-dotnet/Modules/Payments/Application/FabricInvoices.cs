using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>Fabric damage invoices (tailors and riders pay for fabric damaged or lost through their fault).</summary>
public interface IFabricInvoiceRepository
{
    Task<FabricDamageInvoice?> FindAsync(string invoiceId, CancellationToken ct = default);
    Task<IReadOnlyList<FabricDamageInvoice>> ListForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>True when this person already has an unpaid or paid invoice for this order.</summary>
    Task<bool> HasStandingAsync(string orderId, string userId, CancellationToken ct = default);

    Task<(IReadOnlyList<FabricDamageInvoice> Items, int Total)> SearchAsync(
        string? userId, string? orderId, FabricInvoiceStatus? status, PageRequest page, CancellationToken ct = default);

    void Add(FabricDamageInvoice invoice);

    /// <summary>Saves, or returns false when another request saved a conflicting change first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>How tailors and riders pay an invoice: free text from FABRIC_INVOICE_PAY_TO (TailorFit's bank details).</summary>
public sealed record FabricInvoiceOptions(string? PayTo);

internal static class FabricInvoiceMapper
{
    public static FabricInvoiceResponse ToResponse(FabricDamageInvoice i) => new(
        i.Id, i.OrderId, i.UserId, i.PayeeRole.ToString(), i.TripId, i.AmountMinor, i.PaidMinor, i.OutstandingMinor, i.Currency,
        i.Status.ToString(), i.Reason, i.AgreementVersion, i.AgreementAcceptedAtUtc, i.IssuedAtUtc, i.DueAtUtc, i.PaymentReference,
        i.SettledAtUtc, i.WaiveReason);

    public static async Task<Result<PagedResponse<FabricInvoiceResponse>>> SearchAsync(
        IFabricInvoiceRepository invoices, string? userId, string? orderId, string? status, PageRequest page, CancellationToken ct)
    {
        if (!PayoutMapper.TryParse<FabricInvoiceStatus>(status, out var filter))
            return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<FabricInvoiceStatus>())}.");
        var (items, total) = await invoices.SearchAsync(userId, orderId, filter, page, ct);
        return new PagedResponse<FabricInvoiceResponse>(items.Select(ToResponse).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>
/// Who held an order's fabric, for an admin deciding who is at fault: the tailor, and each trip's rider with when they
/// confirmed collecting and handing it on (handover PINs). Lists the invoices already issued for the order.
/// </summary>
public sealed class GetFabricCustody(IOrderWorkflow orders, IFabricCustody custody, IFabricInvoiceRepository invoices)
{
    public async Task<Result<FabricCustodyResponse>> HandleAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is null) return Error.NotFound();

        var trips = await custody.ListForOrderAsync(orderId, ct);
        var issued = await invoices.ListForOrderAsync(orderId, ct);
        return new FabricCustodyResponse(
            order.OrderId, order.Status, order.TailorUserId,
            trips.Select(t => new FabricCustodyTripResponse(t.TripId, t.Kind, t.Status, t.RiderUserId, t.PickedUpAtUtc, t.DroppedOffAtUtc, t.HolderUserIds)).ToList(),
            issued.Select(FabricInvoiceMapper.ToResponse).ToList());
    }
}

/// <summary>
/// An admin invoices the tailor or rider at fault for a customer's damaged or lost fabric. Only on an order that is
/// disputed or whose dispute was settled, only someone who held the fabric (a rider who confirmed collecting it on
/// that trip; a tailor it reached), and only someone who accepted the Fabric Care and Liability Agreement. The
/// person is emailed the amount, the reason and how to pay. Nothing is deducted from their payouts. Audit-logged.
/// </summary>
public sealed class IssueFabricInvoice(
    IOrderWorkflow orders,
    IFabricCustody custody,
    IFabricLiabilityAgreements agreements,
    IFabricInvoiceRepository invoices,
    IAuditLog audit,
    INotificationPublisher notifications,
    FabricInvoiceOptions options,
    TimeProvider clock)
{
    /// <summary>A dispute is open, or was settled with rework, completion or cancellation.</summary>
    public static readonly IReadOnlyList<string> InvoiceableStatuses = ["Disputed", "Rework", "Completed", "Cancelled"];

    private const string FabricRun = "MaterialPickup";

    public async Task<Result<FabricInvoiceResponse>> HandleAsync(
        string adminUserId, string orderId, IssueFabricInvoiceRequest request, CancellationToken ct = default)
    {
        if (!PayoutMapper.TryParse<PayeeRole>(request.LiableParty, out var role) || role is null)
            return Error.Validation("liableParty must be Tailor or Rider.");
        if (request.AmountMinor is null) return Error.Validation("amountMinor is required.");

        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        if (!InvoiceableStatuses.Contains(order.Status))
            return Error.Conflict($"Raise a dispute on the order first; it is {order.Status}.");

        var trips = await custody.ListForOrderAsync(orderId, ct);
        var (userId, tripId, refusal) = role == PayeeRole.Tailor ? Tailor(order, trips, request.TripId) : Rider(trips, request.TripId, request.RiderUserId);
        if (refusal is not null) return refusal;

        var accepted = await agreements.LatestAcceptanceAsync(userId!, ct);
        if (accepted is null)
            return Error.Conflict($"This {role.ToString()!.ToLowerInvariant()} never accepted the fabric liability agreement, so they can't be invoiced under it.");
        if (await invoices.HasStandingAsync(orderId, userId!, ct))
            return Error.Conflict("They already have an invoice for this order. Waive it first to issue a different one.");

        var (invoice, error) = FabricDamageInvoice.Issue(
            orderId, userId!, role.Value, tripId, request.AmountMinor.Value, order.Currency, request.Reason ?? string.Empty,
            accepted.Version, accepted.AcceptedAtUtc, adminUserId, request.DueInDays ?? FabricDamageInvoice.DefaultDueDays, clock.GetUtcNow());
        if (invoice is null) return Error.Validation(error);

        invoices.Add(invoice);
        if (!await invoices.TrySaveChangesAsync(ct))
            return Error.Conflict("They already have an invoice for this order. Waive it first to issue a different one.");

        await audit.RecordAsync(adminUserId, AuditActions.FabricInvoiceIssued, AuditSubjectTypes.FabricInvoice, invoice.Id,
            $"Order {orderId}: {role} {userId} owes {invoice.AmountMinor} {invoice.Currency}. {invoice.Reason}", ct);
        await notifications.NotifyUserAsync(userId!, role.ToString()!, "Fabric damage invoice",
            $"Invoice {invoice.Id}: you owe {Naira.Format(invoice.AmountMinor)} for the fabric on \"{order.Title}\" (order {orderId}), " +
            $"under the fabric liability agreement you accepted on {accepted.AcceptedAtUtc:d MMM yyyy}. Reason: {invoice.Reason} " +
            $"Pay by bank transfer by {invoice.DueAtUtc:d MMM yyyy}, quoting {invoice.Id}." +
            (string.IsNullOrWhiteSpace(options.PayTo) ? " Support will send you the account details." : $" Pay to: {options.PayTo}") +
            " If you disagree, reply through support.",
            sendEmail: true, ct: ct);
        return FabricInvoiceMapper.ToResponse(invoice);
    }

    private static (string? UserId, string? TripId, Error? Refusal) Tailor(
        OrderPaymentInfo order, IReadOnlyList<TripCustody> trips, string? tripId)
    {
        if (!string.IsNullOrWhiteSpace(tripId)) return (null, null, Error.Validation("Leave tripId out when invoicing the tailor."));
        var fabricRuns = trips.Where(t => t.Kind == FabricRun).ToList();
        if (fabricRuns.Count > 0 && fabricRuns.All(t => t.DroppedOffAtUtc is null))
            return (null, null, Error.Conflict("The fabric never reached the tailor: no rider handed it over with the tailor's PIN."));
        return (order.TailorUserId, null, null);
    }

    private static (string? UserId, string? TripId, Error? Refusal) Rider(
        IReadOnlyList<TripCustody> trips, string? tripId, string? riderUserId)
    {
        if (string.IsNullOrWhiteSpace(tripId)) return (null, null, Error.Validation("tripId is required when invoicing a rider."));
        var trip = trips.FirstOrDefault(t => t.TripId == tripId.Trim());
        if (trip is null) return (null, null, Error.Conflict("That trip isn't on this order."));
        if (trip is not { RiderUserId: { } rider, PickedUpAtUtc: not null })
            return (null, null, Error.Conflict("No rider confirmed collecting the goods on that trip."));

        // Goods that changed riders on the way: the admin says which of them is at fault.
        var holders = trip.HolderUserIds is { Count: > 0 } all ? all : [rider];
        var atFault = string.IsNullOrWhiteSpace(riderUserId) ? null : riderUserId.Trim();
        if (atFault is null && holders.Count > 1)
            return (null, null, Error.Validation("Two or more riders held the goods on that trip. Say which one is at fault (riderUserId)."));
        if (atFault is not null && !holders.Contains(atFault))
            return (null, null, Error.Conflict("That rider never held the goods on that trip."));
        return (atFault ?? holders[0], trip.TripId, null);
    }
}

/// <summary>An admin records a bank transfer the tailor or rider made towards an invoice. Audit-logged; they are told.</summary>
public sealed class RecordFabricInvoicePayment(
    IFabricInvoiceRepository invoices, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<FabricInvoiceResponse>> HandleAsync(
        string adminUserId, string invoiceId, RecordFabricInvoicePaymentRequest request, CancellationToken ct = default)
    {
        var reference = request.Reference?.Trim();
        if (string.IsNullOrEmpty(reference) || reference.Length > FabricDamageInvoice.MaxReferenceLength)
            return Error.Validation($"Give the bank transfer reference (max {FabricDamageInvoice.MaxReferenceLength} characters).");
        if (request.AmountMinor is null) return Error.Validation("amountMinor is required.");

        var invoice = await invoices.FindAsync(invoiceId, ct);
        if (invoice is null) return Error.NotFound();
        var refusal = invoice.RecordPayment(request.AmountMinor.Value, reference, adminUserId, clock.GetUtcNow());
        if (refusal is not null) return Error.Conflict(refusal);
        if (!await invoices.TrySaveChangesAsync(ct)) return Error.Conflict("The invoice changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.FabricInvoicePaymentRecorded, AuditSubjectTypes.FabricInvoice, invoice.Id,
            $"{request.AmountMinor} {invoice.Currency} received, reference {reference}. Outstanding {invoice.OutstandingMinor}.", ct);
        await notifications.NotifyUserAsync(invoice.UserId, invoice.PayeeRole.ToString(), "Fabric invoice payment received",
            invoice.Status == FabricInvoiceStatus.Paid
                ? $"Thank you. Invoice {invoice.Id} is fully paid."
                : $"We received {Naira.Format(request.AmountMinor.Value)} for invoice {invoice.Id}. {Naira.Format(invoice.OutstandingMinor)} is still owed.",
            ct: ct);
        return FabricInvoiceMapper.ToResponse(invoice);
    }
}

/// <summary>An admin cancels what is still owed on an invoice, with a reason. Audit-logged; the person is told.</summary>
public sealed class WaiveFabricInvoice(
    IFabricInvoiceRepository invoices, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<FabricInvoiceResponse>> HandleAsync(
        string adminUserId, string invoiceId, PayoutActionRequest request, CancellationToken ct = default)
    {
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, FabricDamageInvoice.MaxReasonLength);
        if (invalid is not null) return invalid;

        var invoice = await invoices.FindAsync(invoiceId, ct);
        if (invoice is null) return Error.NotFound();
        var owed = invoice.OutstandingMinor;
        var refusal = invoice.Waive(reason!, adminUserId, clock.GetUtcNow());
        if (refusal is not null) return Error.Conflict(refusal);
        if (!await invoices.TrySaveChangesAsync(ct)) return Error.Conflict("The invoice changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.FabricInvoiceWaived, AuditSubjectTypes.FabricInvoice, invoice.Id,
            $"{owed} {invoice.Currency} waived. {reason}", ct);
        await notifications.NotifyUserAsync(invoice.UserId, invoice.PayeeRole.ToString(), "Fabric invoice cancelled",
            $"You no longer owe the {Naira.Format(owed)} left on invoice {invoice.Id}.", ct: ct);
        return FabricInvoiceMapper.ToResponse(invoice);
    }
}

/// <summary>Admins list invoices, optionally for one person, one order or in one status.</summary>
public sealed class ListFabricInvoices(IFabricInvoiceRepository invoices)
{
    public Task<Result<PagedResponse<FabricInvoiceResponse>>> HandleAsync(
        string? userId, string? orderId, string? status, PageRequest page, CancellationToken ct = default) =>
        FabricInvoiceMapper.SearchAsync(
            invoices, string.IsNullOrWhiteSpace(userId) ? null : userId.Trim(), string.IsNullOrWhiteSpace(orderId) ? null : orderId.Trim(),
            status, page, ct);
}

/// <summary>The signed-in tailor's or rider's own fabric damage invoices, newest first.</summary>
public sealed class ListMyFabricInvoices(IFabricInvoiceRepository invoices)
{
    public Task<Result<PagedResponse<FabricInvoiceResponse>>> HandleAsync(
        string userId, string? status, PageRequest page, CancellationToken ct = default) =>
        FabricInvoiceMapper.SearchAsync(invoices, userId, null, status, page, ct);
}
