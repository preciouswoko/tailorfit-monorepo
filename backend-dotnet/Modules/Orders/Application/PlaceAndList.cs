using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Orders.Application;

/// <summary>Which orders a list shows: the caller's own, as customer, tailor or assigned rider.</summary>
public sealed record OrderListQuery(string UserId, OrderActor Party, IReadOnlyCollection<OrderStatus>? Statuses, PageRequest Page);

public interface IOrderQueries
{
    Task<(IReadOnlyList<Order> Items, int Total)> ListAsync(OrderListQuery query, CancellationToken ct = default);

    /// <summary>Orders by id, untracked.</summary>
    Task<IReadOnlyList<Order>> FindManyAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default);

    /// <summary>The customer's orders for these designs that weren't cancelled, newest first, untracked.</summary>
    Task<IReadOnlyList<Order>> ListForDesignsAsync(string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default);

    /// <summary>The customer's orders still waiting for the tailor or for payment.</summary>
    Task<int> CountAwaitingAsync(string customerUserId, CancellationToken ct = default);

    /// <summary>Ids of rider-delivery orders where a trip is due or under way, least recently changed first.</summary>
    Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default);

    /// <summary>Ids of orders in <paramref name="status"/> that haven't changed since before <paramref name="before"/>, oldest first.</summary>
    Task<IReadOnlyList<string>> ListInStatusSinceBeforeAsync(OrderStatus status, DateTimeOffset before, int limit, CancellationToken ct = default);

    /// <summary>
    /// Ids of orders still being made whose completion date (or remake date) is before <paramref name="before"/>, not yet
    /// marked late and with no extension request waiting for the customer (T29), earliest date first.
    /// </summary>
    Task<IReadOnlyList<string>> ListPastCompletionDateAsync(DateOnly before, int limit, CancellationToken ct = default);

    /// <summary>Ids of orders in <paramref name="status"/> unchanged since before <paramref name="before"/> that had fewer than <paramref name="level"/> reminders, oldest first.</summary>
    Task<IReadOnlyList<string>> ListQuietAsync(OrderStatus status, DateTimeOffset before, int level, int limit, CancellationToken ct = default);

    /// <summary>Ids of cancelled orders whose fabric is still at the tailor, due back before <paramref name="dueBefore"/>, with fewer than <paramref name="level"/> reminders.</summary>
    Task<IReadOnlyList<string>> ListFabricReturnsDueAsync(DateTimeOffset dueBefore, int level, int limit, CancellationToken ct = default);

    /// <summary>One of this tailor's orders whose fabric they are holding back, or null.</summary>
    Task<string?> FindHeldBackFabricAsync(string tailorUserId, CancellationToken ct = default);

    /// <summary>Every order matching the admin filters, most recently changed first, with its riders, untracked.</summary>
    Task<(IReadOnlyList<Order> Items, int Total)> SearchAsync(AdminOrderQuery query, CancellationToken ct = default);

    /// <summary>Number of completed orders for this customer grouped by assigned rider user id.</summary>
    Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(string customerUserId, CancellationToken ct = default);

    /// <summary>Ids of every order this customer placed, in any status.</summary>
    Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default);
}

/// <summary>
/// The admin orders table's filters. <paramref name="Term"/> matches part of an order id;
/// <paramref name="PartyUserIds"/> matches orders where any of these users is the customer, tailor or a rider. When
/// both are given an order matches either.
/// </summary>
public sealed record AdminOrderQuery(
    IReadOnlyCollection<OrderStatus>? Statuses, string? Term, IReadOnlyCollection<string>? PartyUserIds, PageRequest Page);

public static class OrderGroups
{
    public static readonly string[] Names = ["InProgress", "Completed", "Cancelled"];

    /// <summary>The statuses in a group, null for all, or false when the name is unknown.</summary>
    public static bool TryParse(string? group, out IReadOnlyCollection<OrderStatus>? statuses)
    {
        statuses = null;
        if (string.IsNullOrWhiteSpace(group)) return true;
        var name = Names.FirstOrDefault(n => string.Equals(n, group.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name is null) return false;
        statuses = Enum.GetValues<OrderStatus>().Where(s => OrderStatuses.GroupOf(s) == name).ToList();
        return true;
    }
}

/// <summary>Short-lived links to the photos of what the customer picked, cover first.</summary>
public sealed class OrderDesignPhotos(ICustomRequestRepository customRequests, IObjectStorage storage)
{
    private const int LinkMinutes = 60;

    public async Task<IReadOnlyList<string>> LinksAsync(Order order, CancellationToken ct = default)
    {
        if (!storage.IsConfigured) return [];

        IEnumerable<string> keys = order.DesignPhotoObjectKeys;
        if (order.CustomRequestId is not null)
        {
            var request = await customRequests.FindAsync(order.CustomRequestId, ct);
            keys = request?.Photos.OrderBy(p => p.CreatedAtUtc).Select(p => p.ObjectKey) ?? [];
        }
        return keys.Select(key => storage.CreatePresignedGetUrl(key, LinkMinutes)).ToList();
    }
}

/// <summary>Builds what each role may see of an order (data minimisation, NDPA).</summary>
public sealed class OrderDetailMapper(
    IMeasurementSets measurementSets, DesignSpecs designSpecs, OrderDesignPhotos designPhotos, OrderTimelines timelines,
    IWishlistGifts? wishlistGifts = null)
{
    public async Task<OrderDetailResponse> ToDetailAsync(Order order, OrderActor viewer, CancellationToken ct = default)
    {
        var timeline = await timelines.DescribeAsync(order, viewer, ct);
        var seesWork = viewer is OrderActor.Customer or OrderActor.Tailor or OrderActor.Admin;
        var seesAddresses = viewer is OrderActor.Customer or OrderActor.Rider or OrderActor.Admin;
        var seesMoney = viewer is OrderActor.Customer or OrderActor.Admin;

        long? giftCreditMinor = null;
        string? giftPayerName = null;
        long? balanceDueMinor = null;
        if (seesMoney && wishlistGifts is not null && order.Status is OrderStatus.Placed or OrderStatus.Accepted
            && order.DesignId is { } designId && order.Charges is { } orderCharges)
        {
            var gift = await wishlistGifts.FindFundedAsync(order.CustomerUserId, designId, ct);
            if (gift is not null)
            {
                giftCreditMinor = Math.Min(gift.AmountMinor, orderCharges.TotalMinor);
                giftPayerName = gift.PayerName;
                balanceDueMinor = Math.Max(0, orderCharges.TotalMinor - gift.AmountMinor);
            }
        }

        OrderMeasurementsResponse? measurements = null;
        if (seesWork && order.MeasurementVersionId is not null)
        {
            var version = await measurementSets.FindVersionAsync(order.MeasurementVersionId, ct);
            if (version is not null)
            {
                var meta = await measurementSets.FindSetMetaAsync(version.SetId, ct);
                measurements = new(
                    version.VersionId, version.SetId, version.Number, version.IsEstimate,
                    version.Values, version.Notes, meta?.Name, meta?.Relationship, meta?.Gender, version.Unusual);
            }
        }

        return new OrderDetailResponse(
            timeline.OrderId, timeline.Title, timeline.Status, OrderStatuses.GroupOf(order.Status), timeline.PriceMinor,
            timeline.Currency, timeline.RequiresMaterialPickup, timeline.CompletionDate, timeline.NextActions, timeline.Events,
            order.DesignId, order.TailorId, order.PlacedAtUtc,
            seesWork ? order.Notes : null,
            measurements,
            seesAddresses ? ToDto(order.DeliveryAddress) : null,
            seesAddresses ? ToDto(order.MaterialPickupAddress) : null,
            viewer is OrderActor.Customer or OrderActor.Admin ? ToResponse(order.Charges, order.Currency, order.Delivery) : null,
            (order.Delivery?.Method ?? DeliveryMethod.Delivery).ToString(),
            order.CancellationTermsAcceptedAtUtc,
            order.CustomRequestId,
            order.CustomQuoteId,
            order.PreferredRiderId,
            seesWork ? designSpecs.ToResponse(order.DesignSpec) : null,
            viewer is OrderActor.Tailor && order.Charges is { DiscountPaidByTailor: true, VoucherCode: { } code } charges
                ? new OrderTailorVoucherResponse(code, charges.DiscountMinor)
                : null,
            seesWork ? await designPhotos.LinksAsync(order, ct) : null,
            seesWork ? ToLengths(order, measurements) : null,
            seesWork ? order.ScanFaultAtUtc : null,
            giftCreditMinor,
            giftPayerName,
            balanceDueMinor);
    }

    private static OrderLengthsResponse? ToLengths(Order order, OrderMeasurementsResponse? measurements)
    {
        if (order.TopHem is null && order.TrouserHem is null) return null;
        BodyHeights? body = measurements is
        {
            IsEstimate: true,
            Values: { HeightCm: { } height, BackLengthCm: { } back, OutseamCm: { } outseam, InseamCm: { } inseam }
        }
            ? new(height, back, outseam, inseam)
            : null;
        return new OrderLengthsResponse(
            order.TopHem?.ToString(),
            body is not null && order.TopHem is { } top ? GarmentLengths.TopCm(top, body) : null,
            order.TrouserHem?.ToString(),
            body is not null && order.TrouserHem is { } trouser ? GarmentLengths.TrouserCm(trouser, body) : null);
    }

    public static OrderChargesResponse? ToResponse(OrderCharges? c, string currency, OrderDelivery? delivery)
    {
        if (c is null) return null;
        var lines = new List<OrderChargeLine> { new("Garment", c.GarmentMinor, c.GarmentTaxMinor) };
        if (c.DeliveryFeeMinor > 0) lines.Add(new("Delivery", c.DeliveryFeeMinor, c.DeliveryTaxMinor));
        if (c.ServiceFeeMinor > 0) lines.Add(new("ServiceFee", c.ServiceFeeMinor, c.ServiceFeeTaxMinor));
        if (c.DeliveryExtrasMinor > 0) lines.Add(new("DeliveryExtras", c.DeliveryExtrasMinor, 0));
        if (c.DiscountMinor > 0) lines.Add(new("Discount", -c.DiscountMinor, -c.DiscountTaxMinor));
        return new OrderChargesResponse(
            lines, c.TotalMinor, c.TaxMinor, currency, c.DeliveryLegs,
            c.TaxName is null ? null : new OrderTaxResponse(c.TaxName, c.TaxCountryCode, c.TaxRateBps),
            ToResponse(delivery, c.DeliveryExtrasMinor),
            c.VoucherCode);
    }

    private static OrderDeliveryResponse? ToResponse(OrderDelivery? d, long extrasMinor)
    {
        if (d is null) return null;
        var trips = new List<OrderDeliveryTripResponse>();
        if (d.HasMaterialPickupTrip)
            trips.Add(new("MaterialPickup", d.PickupDistanceMeters, d.PickupDurationSeconds, d.PickupBaseMinor, d.PickupDistanceFeeMinor,
                d.PickupHandlingMinor, 0, d.PickupLongDistanceMinor, d.PickupTripMinor, d.PickupFreeTrip));
        if (d.Method == DeliveryMethod.Delivery)
            trips.Add(new("Delivery", d.DeliveryDistanceMeters, d.DeliveryDurationSeconds, d.DeliveryBaseMinor, d.DeliveryDistanceFeeMinor,
                d.DeliveryHandlingMinor, d.DeliveryExpressMinor, d.DeliveryLongDistanceMinor, d.DeliveryTripMinor, d.DeliveryFreeTrip));
        return new OrderDeliveryResponse(
            d.Method.ToString(), d.Express, trips, d.TotalMinor, extrasMinor, extrasMinor > 0 ? OrderCharges.ExtrasPolicy : null);
    }

    public static OrderSummaryResponse ToSummary(Order order) => new(
        order.Id, order.DesignId, order.Title, order.Status.ToString(), OrderStatuses.GroupOf(order.Status), order.PriceMinor,
        order.Currency, order.CompletionDate, order.PlacedAtUtc, order.UpdatedAtUtc, order.CustomRequestId, order.CustomQuoteId);

    private static OrderAddressDto? ToDto(OrderAddress? a) =>
        a is null ? null : new(a.Line, a.City, a.Region, a.CountryCode, a.PostalCode, a.PhoneNumber, a.Directions, a.Latitude, a.Longitude);
}

/// <summary>
/// A customer orders a design. The design must be orderable now and the measurement version must be theirs. Title,
/// price and tailor are copied from the design and the pricing rules are stored, so later edits change nothing.
/// </summary>
public sealed class PlaceOrder(
    IOrderRepository orders,
    IOrderQueries queries,
    ICustomRequestRepository customRequests,
    IDesignCatalogue catalogue,
    ITailorDirectory tailors,
    IRiderDirectory riders,
    IMeasurementSets measurementSets,
    IPricingRules pricing,
    IRoutePlanner routes,
    IFreeTrips freeTrips,
    IVouchers vouchers,
    INotificationPublisher notifications,
    DesignSpecs designSpecs,
    OrderDetailMapper mapper,
    TimeProvider clock)
{
    public const int MaxAwaitingOrders = 20;

    private sealed record OrderSource(
        string? DesignId,
        string TailorId,
        string TailorUserId,
        string Title,
        long PriceMinor,
        string Currency,
        double TailorLatitude,
        double TailorLongitude,
        bool CustomerSuppliesMaterial,
        CustomRequest? CustomRequest,
        CustomRequestQuote? CustomQuote);

    private sealed record Prepared(
        OrderSource Source, OrderAddress Delivery, OrderAddress? Pickup, CheckoutQuote Quote, OrderDelivery DeliverySnapshot, string? PreferredRiderId,
        HemLevel? TopHem, HemLevel? TrouserHem);

    public async Task<Result<OrderDetailResponse>> HandleAsync(string customerUserId, PlaceOrderRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.MeasurementVersionId)) return Error.Validation("measurementVersionId is required.");
        if (!request.AcceptCancellationTerms) return Error.Validation(OrderMessages.AcceptCancellationTerms);
        var prepared = await PrepareAsync(customerUserId, request, ct);
        if (!prepared.IsSuccess) return prepared.Error!;
        var (source, delivery, pickup, quote, deliverySnapshot, preferredRiderId, topHem, trouserHem) = prepared.Value!;

        var spec = await ResolveDesignSpecAsync(customerUserId, request, source, ct);
        if (!spec.IsSuccess) return spec.Error!;

        var version = await measurementSets.FindOwnedVersionAsync(customerUserId, request.MeasurementVersionId.Trim(), ct);
        if (version is null) return Error.Validation("Choose one of your own measurement versions.");

        if (await queries.CountAwaitingAsync(customerUserId, ct) >= MaxAwaitingOrders)
            return Error.Conflict($"You have {MaxAwaitingOrders} orders waiting for a tailor or payment. Pay for or cancel some first.");

        var now = clock.GetUtcNow();
        var rules = quote.Pricing;
        var order = Order.Place(new OrderPlacement(
            customerUserId, source.TailorId, source.TailorUserId, source.DesignId, source.Title, source.PriceMinor,
            version.SetId, version.VersionId, delivery, pickup, request.Notes,
            new OrderPricing(
                rules.CommissionBps, rules.TailorShareBps, rules.RiderFeePerLegMinor, rules.RiderCommissionBps, rules.RiderShareBps,
                rules.CommissionRuleId, rules.RiderFeeRuleId, rules.RiderCommissionRuleId, rules.ResolvedAtUtc,
                rules.ServiceFeeBps, rules.ServiceFeeRuleId),
            ToCharges(quote, delivery.CountryCode, deliverySnapshot.Trips),
            deliverySnapshot,
            source.CustomRequest?.Id,
            source.CustomQuote?.Id,
            preferredRiderId,
            spec.Value,
            source.DesignId is null ? null : await catalogue.ListPhotoKeysAsync(source.DesignId, ct),
            topHem,
            trouserHem),
            now);

        if (source.CustomRequest is not null && source.CustomQuote is not null)
        {
            var acceptRefusal = order.Apply(OrderStatus.Accepted, OrderActor.Tailor, source.TailorUserId,
                "Quoted and accepted via custom design request.", now);
            if (acceptRefusal is not null) return Error.Conflict(acceptRefusal.Message);

            var awardProblem = source.CustomRequest.AwardQuote(source.CustomQuote.Id, order.Id, now);
            if (awardProblem is not null) return Error.Conflict(awardProblem);
        }

        orders.Add(order);
        // Free trips and the voucher are taken in the same save as the order: all of it happens or none does.
        if (quote.Delivery is not null)
        {
            var staged = await freeTrips.StageAsync(customerUserId, order.Id, quote.Delivery.Trips, ct);
            if (!staged.IsSuccess) return staged.Error!;
        }
        if (quote.Voucher is not null)
        {
            var staged = await vouchers.StageAsync(customerUserId, order.Id, quote.Voucher, ct);
            if (!staged.IsSuccess) return staged.Error!;
        }
        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        if (source.CustomQuote is not null)
        {
            await notifications.NotifyUserAsync(
                order.TailorUserId, "Tailor", "Your quote was picked",
                $"A customer chose your quote for \"{order.Title}\". The order is accepted and waiting for their payment.",
                link: new NotificationLink(order.Id), ct: ct);
        }
        else
        {
            await notifications.NotifyUserAsync(
                order.TailorUserId, "Tailor", "New order",
                $"Great news! You have a new order for \"{order.Title}\". Please accept or decline it soon.",
                link: new NotificationLink(order.Id), ct: ct);
        }

        return await mapper.ToDetailAsync(order, OrderActor.Customer, ct);
    }

    /// <summary>The checkout breakdown the customer would get now, without placing the order.</summary>
    public async Task<Result<OrderChargesResponse>> QuoteAsync(string customerUserId, PlaceOrderRequest request, CancellationToken ct = default)
    {
        var prepared = await PrepareAsync(customerUserId, request, ct);
        if (!prepared.IsSuccess) return prepared.Error!;
        var p = prepared.Value!;
        return OrderDetailMapper.ToResponse(ToCharges(p.Quote, p.Delivery.CountryCode, p.DeliverySnapshot.Trips), p.Source.Currency, p.DeliverySnapshot)!;
    }

    private async Task<Result<Prepared>> PrepareAsync(string customerUserId, PlaceOrderRequest request, CancellationToken ct)
    {
        var hasDesign = !string.IsNullOrWhiteSpace(request.DesignId);
        var hasQuote = !string.IsNullOrWhiteSpace(request.CustomQuoteId);
        if (hasDesign == hasQuote)
            return Error.Validation("Provide either designId or customQuoteId, not both.");
        if (request.DeliveryAddress is null) return Error.Validation("deliveryAddress is required.");
        if (request.Notes?.Trim().Length > Order.MaxNotesLength)
            return Error.Validation($"notes is too long (max {Order.MaxNotesLength} characters).");
        if (!TryParseHem(request.TopHem, out var topHem))
            return Error.Validation($"topHem must be one of {string.Join(", ", Enum.GetNames<HemLevel>())}.");
        if (!TryParseHem(request.TrouserHem, out var trouserHem) || trouserHem is { } hem && !GarmentLengths.SuitsTrousers(hem))
            return Error.Validation($"trouserHem must be one of {string.Join(", ", Enum.GetValues<HemLevel>().Where(GarmentLengths.SuitsTrousers))}.");
        if (!TryParseMethod(request.DeliveryMethod, out var method))
            return Error.Validation("deliveryMethod must be Delivery or SelfPickup.");
        if (method == DeliveryMethod.SelfPickup && request.MaterialPickupAddress is not null)
            return Error.Validation("With self-pickup, take your fabric to the tailor yourself: leave materialPickupAddress empty.");
        if (method == DeliveryMethod.SelfPickup && request.Express)
            return Error.Validation("Express applies to rider delivery only.");

        var preferredRiderId = string.IsNullOrWhiteSpace(request.PreferredRiderId) ? null : request.PreferredRiderId.Trim();
        RiderReference? preferredRider = null;
        if (preferredRiderId is not null)
        {
            if (method == DeliveryMethod.SelfPickup)
                return Error.Validation("preferredRiderId applies to rider delivery only.");
            preferredRider = await riders.FindAsync(preferredRiderId, ct);
            if (preferredRider is not { IsVerified: true })
                return Error.Validation("Choose a verified TailorFit rider, or leave preferredRiderId empty for automatic dispatch.");
        }

        var sourceResult = hasDesign
            ? await ResolveDesignSourceAsync(request.DesignId!.Trim(), ct)
            : await ResolveQuoteSourceAsync(customerUserId, request.CustomQuoteId!.Trim(), ct);
        if (!sourceResult.IsSuccess) return sourceResult.Error!;
        var source = sourceResult.Value!;

        if (source.CustomerSuppliesMaterial && method == DeliveryMethod.Delivery && request.MaterialPickupAddress is null)
            return Error.Validation("Delivery includes the fabric run: add materialPickupAddress so a rider can collect your fabric and take it to the tailor. If you'd rather drop it off yourself, choose self-pickup.");
        if (!source.CustomerSuppliesMaterial && request.MaterialPickupAddress is not null)
            return Error.Validation("Your tailor is supplying the material for this order, so leave materialPickupAddress empty.");

        var (delivery, deliveryProblem) = ToAddress("deliveryAddress", request.DeliveryAddress);
        if (deliveryProblem is not null) return Error.Validation(deliveryProblem);
        OrderAddress? pickup = null;
        if (request.MaterialPickupAddress is not null)
        {
            (pickup, var pickupProblem) = ToAddress("materialPickupAddress", request.MaterialPickupAddress);
            if (pickupProblem is not null) return Error.Validation(pickupProblem);
        }

        // The app lists riders by delivery city, so any other rider is a stale or hand-made choice.
        if (preferredRider is not null && !string.Equals(preferredRider.City.Trim(), delivery!.City.Trim(), StringComparison.OrdinalIgnoreCase))
            return Error.Validation("This rider works in another city. Choose a rider from the delivery city, or leave preferredRiderId empty for automatic dispatch.");

        if (method == DeliveryMethod.Delivery)
        {
            if (!delivery!.HasLocation) return Error.Validation("deliveryAddress.latitude and longitude are required for delivery: drop a pin on the map.");
            if (pickup is { HasLocation: false }) return Error.Validation("materialPickupAddress.latitude and longitude are required: drop a pin on the map.");
        }

        var tailor = new GeoCoordinate(source.TailorLatitude, source.TailorLongitude);
        RouteEstimate? deliveryRoute = null, pickupRoute = null;
        if (method == DeliveryMethod.Delivery)
        {
            if (!routes.IsConfigured) return Error.Unavailable("Delivery prices aren't available right now. Try again later, or collect from the tailor.");
            deliveryRoute = await routes.DriveAsync(tailor, Point(delivery!), ct);
            if (pickup is not null) pickupRoute = await routes.DriveAsync(Point(pickup), tailor, ct);
            if (deliveryRoute is null || (pickup is not null && pickupRoute is null))
                return Error.Unavailable("We couldn't find a road route for this delivery. Check the pin, try again later, or collect from the tailor.");
        }

        var quoted = await pricing.QuoteAsync(
            new CheckoutQuoteRequest(
                customerUserId, source.TailorUserId, source.PriceMinor, source.Currency, delivery!.CountryCode,
                deliveryRoute is null ? null : new DeliveryQuoteRequest(delivery.City, deliveryRoute.DistanceMeters, pickupRoute?.DistanceMeters, request.Express),
                VoucherCode: request.VoucherCode),
            ct);
        if (!quoted.IsSuccess) return quoted.Error!;
        var quote = quoted.Value!;

        var snapshot = quote.Delivery is null
            ? OrderDelivery.SelfPickup(source.TailorLatitude, source.TailorLongitude)
            : ToSnapshot(quote.Delivery, request.Express, tailor, deliveryRoute!, pickupRoute);
        return new Prepared(source, delivery, pickup, quote, snapshot, preferredRiderId, topHem, trouserHem);
    }

    /// <summary>
    /// The design spec the order keeps (T38): a quote's order takes its custom request's spec; a design order may name the
    /// design idea it was chosen in, whose choice must be that same catalogue design.
    /// </summary>
    private async Task<Result<DesignSpec?>> ResolveDesignSpecAsync(
        string customerUserId, PlaceOrderRequest request, OrderSource source, CancellationToken ct)
    {
        var ideaId = string.IsNullOrWhiteSpace(request.DesignIdeaId) ? null : request.DesignIdeaId.Trim();
        if (source.CustomRequest is not null)
        {
            if (ideaId is not null)
                return Error.Validation("A quote's order uses its custom request's design: leave designIdeaId empty.");
            return Result<DesignSpec?>.Success(source.CustomRequest.DesignSpec);
        }
        if (ideaId is null) return Result<DesignSpec?>.Success(null);

        var spec = await designSpecs.FindChosenAsync(customerUserId, ideaId, ct);
        if (spec is null) return Error.Validation(DesignSpecs.NotChosen);
        if (spec.IsConcept || spec.CatalogueDesignId != source.DesignId)
            return Error.Validation("The design chosen in these design ideas isn't this design. Concept designs are made through a custom request.");
        return Result<DesignSpec?>.Success(spec);
    }

    private async Task<Result<OrderSource>> ResolveDesignSourceAsync(string designId, CancellationToken ct)
    {
        var design = await catalogue.FindOrderableAsync(designId, ct);
        if (design is null) return Error.Validation("This design can't be ordered right now.");
        if (design.Currency != "NGN") return Error.Validation("This design's currency isn't supported yet.");
        return new OrderSource(
            design.DesignId, design.TailorId, design.TailorUserId, design.Title, design.PriceMinor, design.Currency,
            design.TailorLatitude, design.TailorLongitude, CustomerSuppliesMaterial: true, null, null);
    }

    private async Task<Result<OrderSource>> ResolveQuoteSourceAsync(string customerUserId, string quoteId, CancellationToken ct)
    {
        var customRequest = await customRequests.FindByQuoteIdAsync(quoteId, ct);
        if (customRequest is null || customRequest.CustomerUserId != customerUserId)
            return Error.Validation("This quote isn't available for your account.");
        var now = clock.GetUtcNow();
        if (!customRequest.IsEffectivelyOpen(now))
            return Error.Conflict("This custom request is no longer open.");

        var customQuote = customRequest.Quotes.FirstOrDefault(q => string.Equals(q.Id, quoteId, StringComparison.Ordinal));
        if (customQuote is null || customQuote.Status != CustomQuoteStatus.Submitted)
            return Error.Conflict("This quote is no longer available.");
        if (customQuote.Currency != "NGN")
            return Error.Validation("This quote's currency isn't supported yet.");

        var tailorRef = await tailors.FindByUserAsync(customQuote.TailorUserId, ct);
        var tailorLocation = await tailors.FindLocationAsync(customQuote.TailorUserId, ct);
        // A tailor blacklisted after quoting can't take the order either (T41).
        if (tailorRef is null || !tailorRef.IsVerified || tailorLocation is null
            || await tailors.IsBlacklistedAsync(customQuote.TailorUserId, ct))
            return Error.Conflict("This tailor isn't currently available to take orders.");

        return new OrderSource(
            DesignId: null,
            customQuote.TailorId,
            customQuote.TailorUserId,
            customRequest.Title,
            customQuote.PriceMinor,
            customQuote.Currency,
            tailorLocation.Latitude,
            tailorLocation.Longitude,
            CustomerSuppliesMaterial: customRequest.HasMaterial,
            customRequest,
            customQuote);
    }

    private static OrderDelivery ToSnapshot(DeliveryQuote quote, bool express, GeoCoordinate tailor, RouteEstimate deliveryRoute, RouteEstimate? pickupRoute)
    {
        var trip = quote.Trips.Single(t => t.Kind == "Delivery");
        var fabric = quote.Trips.SingleOrDefault(t => t.Kind == "MaterialPickup");
        return new OrderDelivery(
            DeliveryMethod.Delivery, express, tailor.Latitude, tailor.Longitude, quote.TariffId, quote.FixedFeeRuleId,
            trip.DistanceMeters, deliveryRoute.DurationSeconds, trip.BaseMinor, trip.DistanceFeeMinor, trip.HandlingMinor, trip.ExpressMinor,
            trip.LongDistanceMinor,
            fabric is not null,
            fabric?.DistanceMeters ?? 0, pickupRoute?.DurationSeconds ?? 0, fabric?.BaseMinor ?? 0, fabric?.DistanceFeeMinor ?? 0,
            fabric?.HandlingMinor ?? 0, fabric?.LongDistanceMinor ?? 0,
            fabric?.RiderBasisMinor ?? 0, trip.RiderBasisMinor, fabric?.FreeTrip, trip.FreeTrip);
    }

    private static GeoCoordinate Point(OrderAddress address) => new(address.Latitude!.Value, address.Longitude!.Value);

    private static bool TryParseHem(string? value, out HemLevel? hem)
    {
        hem = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var name = Enum.GetNames<HemLevel>().FirstOrDefault(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name is null) return false;
        hem = Enum.Parse<HemLevel>(name);
        return true;
    }

    private static bool TryParseMethod(string? value, out DeliveryMethod method)
    {
        method = DeliveryMethod.Delivery;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var name = Enum.GetNames<DeliveryMethod>().FirstOrDefault(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out method);
    }

    private static OrderCharges ToCharges(CheckoutQuote quote, string countryCode, int deliveryLegs)
    {
        ChargeLine? Line(string kind) => quote.Lines.FirstOrDefault(l => l.Kind == kind);
        var garment = Line("Garment")!;
        var delivery = Line("Delivery");
        var service = Line("ServiceFee");
        var extras = Line("DeliveryExtras");
        return new OrderCharges(
            garment.AmountMinor, garment.TaxMinor,
            deliveryLegs, delivery?.AmountMinor ?? 0, delivery?.TaxMinor ?? 0,
            service?.AmountMinor ?? 0, service?.TaxMinor ?? 0,
            quote.TotalMinor, quote.TaxMinor,
            quote.Tax?.TaxRuleId, quote.Tax?.Name, quote.Tax?.CountryCode ?? countryCode, quote.Tax?.RateBps ?? 0,
            extras?.AmountMinor ?? 0,
            quote.Voucher?.DiscountMinor ?? 0, quote.Voucher?.DiscountTaxMinor ?? 0,
            quote.Voucher?.VoucherId, quote.Voucher?.Code, quote.Voucher?.PaidByTailor ?? false).Checked();
    }

    private static (OrderAddress? Address, string? Problem) ToAddress(string label, OrderAddressDto dto) =>
        OrderAddress.Create(label, dto.Line, dto.City, dto.Region, dto.CountryCode, dto.PostalCode, dto.PhoneNumber, dto.Directions, dto.Latitude, dto.Longitude);
}

/// <summary>An order with what the caller's role may see. Anyone not on it gets 404.</summary>
public sealed class GetOrder(IOrderRepository orders, OrderDetailMapper mapper)
{
    public async Task<Result<OrderDetailResponse>> HandleAsync(string userId, string role, string orderId, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        var order = await orders.FindAsync(orderId, ct);
        if (actor is null || order is null || !order.IsParticipant(userId, actor.Value)) return Error.NotFound();
        return await mapper.ToDetailAsync(order, actor.Value, ct);
    }
}

/// <summary>Each role's own orders, newest first, optionally one group (decision 1).</summary>
public sealed class ListMyOrders(IOrderQueries queries)
{
    public async Task<Result<PagedResponse<OrderSummaryResponse>>> HandleAsync(
        string userId, string role, string? group, PageRequest page, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        if (actor is not (OrderActor.Customer or OrderActor.Tailor or OrderActor.Rider)) return Error.Forbidden();
        if (!OrderGroups.TryParse(group, out var statuses))
            return Error.Validation($"group must be one of {string.Join(", ", OrderGroups.Names)}.");

        var (items, total) = await queries.ListAsync(new OrderListQuery(userId, actor.Value, statuses, page), ct);
        return new PagedResponse<OrderSummaryResponse>(items.Select(OrderDetailMapper.ToSummary).ToList(), page.Page, page.PageSize, total);
    }
}
