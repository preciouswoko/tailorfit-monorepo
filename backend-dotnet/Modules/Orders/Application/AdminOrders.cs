using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// The admin orders table (T26): every order, filtered by stage or group, searched by order id or by a person's name,
/// email, phone or user id. Each row names the customer, tailor and riders.
/// </summary>
public sealed class ListAdminOrders(IOrderQueries queries, IUserDirectory users)
{
    public const int MaxSearchLength = 100;

    /// <summary>How many people a name search may match; a broader term should be narrowed.</summary>
    public const int MaxPeopleMatched = 50;

    public async Task<Result<PagedResponse<AdminOrderSummaryResponse>>> HandleAsync(
        string? status, string? group, string? search, PageRequest page, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(status) && !string.IsNullOrWhiteSpace(group))
            return Error.Validation("Filter by status or by group, not both.");

        IReadOnlyCollection<OrderStatus>? statuses;
        if (!string.IsNullOrWhiteSpace(status))
        {
            var parsed = OrderStatusNames.Parse(status);
            if (parsed is null) return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<OrderStatus>())}.");
            statuses = [parsed.Value];
        }
        else if (!OrderGroups.TryParse(group, out statuses))
        {
            return Error.Validation($"group must be one of {string.Join(", ", OrderGroups.Names)}.");
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term?.Length > MaxSearchLength) return Error.Validation($"search is too long (max {MaxSearchLength} characters).");

        IReadOnlyCollection<string>? people = null;
        if (term is not null)
            people = [term, .. await users.SearchUserIdsAsync(term, MaxPeopleMatched, ct)];

        var (items, total) = await queries.SearchAsync(new AdminOrderQuery(statuses, term, people, page), ct);
        var names = await NamesAsync(items, ct);
        return new PagedResponse<AdminOrderSummaryResponse>(
            items.Select(o => ToSummary(o, names)).ToList(), page.Page, page.PageSize, total);
    }

    private async Task<IReadOnlyDictionary<string, string>> NamesAsync(IReadOnlyList<Order> orders, CancellationToken ct)
    {
        var ids = orders.SelectMany(PartyIds).Distinct().ToList();
        var contacts = await users.GetContactsAsync(ids, ct);
        return contacts.ToDictionary(c => c.UserId, c => c.FullName);
    }

    private static IEnumerable<string> PartyIds(Order o) =>
        new[] { o.CustomerUserId, o.TailorUserId }.Concat(o.Riders.Select(r => r.RiderUserId));

    private static AdminOrderSummaryResponse ToSummary(Order o, IReadOnlyDictionary<string, string> names)
    {
        AdminOrderParty Party(string userId) => new(userId, names.GetValueOrDefault(userId));
        return new AdminOrderSummaryResponse(
            o.Id, o.Title, o.Status.ToString(), OrderStatuses.GroupOf(o.Status), o.StatusBeforeDispute?.ToString(),
            Party(o.CustomerUserId), Party(o.TailorUserId), o.Riders.Select(r => Party(r.RiderUserId)).ToList(),
            o.PriceMinor, o.Charges?.TotalMinor ?? 0, o.Currency, (o.Delivery?.Method ?? DeliveryMethod.Delivery).ToString(),
            o.PlacedAtUtc, o.UpdatedAtUtc);
    }
}

/// <summary>One order for operations: the admin's view of the order plus the contact details of everyone on it.</summary>
public sealed class GetAdminOrder(IOrderRepository orders, OrderDetailMapper mapper, IUserDirectory users)
{
    public async Task<Result<AdminOrderDetailResponse>> HandleAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null) return Error.NotFound();

        var detail = await mapper.ToDetailAsync(order, OrderActor.Admin, ct);
        var riderIds = order.Riders.Select(r => r.RiderUserId).ToList();
        var contacts = (await users.GetContactsAsync([order.CustomerUserId, order.TailorUserId, .. riderIds], ct))
            .ToDictionary(c => c.UserId);

        AdminOrderContact Contact(string userId) => contacts.TryGetValue(userId, out var c)
            ? new(userId, c.FullName, c.Email, c.PhoneNumber)
            : new(userId, null, null, null);

        return new AdminOrderDetailResponse(
            detail, order.StatusBeforeDispute?.ToString(), Contact(order.CustomerUserId), Contact(order.TailorUserId),
            riderIds.Select(Contact).ToList());
    }
}

/// <summary>Order status names from the wire, case-insensitive.</summary>
public static class OrderStatusNames
{
    public static OrderStatus? Parse(string? value) =>
        Enum.GetValues<OrderStatus>()
            .Select(s => (OrderStatus?)s)
            .FirstOrDefault(s => string.Equals(s.ToString(), value?.Trim(), StringComparison.OrdinalIgnoreCase));
}
