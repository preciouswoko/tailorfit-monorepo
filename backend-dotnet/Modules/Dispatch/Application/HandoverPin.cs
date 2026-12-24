using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// Whether a handover needs its PIN: always for the tailor's handovers and goods passing between riders (the fabric reaching the tailor releases
/// money), and for the customer's only while they keep their PIN on (the default). The same setting covers an order the
/// customer collects from the tailor, which Orders asks about through <see cref="ICollectionCodeSetting"/>.
/// </summary>
public sealed class HandoverPinPolicy(ICustomerHandoverSettingsRepository settings) : ICollectionCodeSetting
{
    public async Task<bool> IsRequiredAsync(DeliveryLeg leg, HandoverStage stage, string customerUserId, CancellationToken ct = default) =>
        leg.CodeHolder(stage) != HandoverParty.Customer || await CustomerRequiresPinAsync(customerUserId, ct);

    public async Task<bool> CustomerRequiresPinAsync(string customerUserId, CancellationToken ct = default) =>
        (await settings.FindAsync(customerUserId, ct))?.RequirePin ?? true;
}

/// <summary>The signed-in customer's handover PIN setting.</summary>
public sealed class GetMyHandoverPin(ICustomerHandoverSettingsRepository settings)
{
    public async Task<HandoverPinSettingResponse> HandleAsync(string customerUserId, CancellationToken ct = default)
    {
        var mine = await settings.FindAsync(customerUserId, ct);
        return new HandoverPinSettingResponse(mine?.RequirePin ?? true, mine?.UpdatedAtUtc);
    }
}

/// <summary>
/// The customer turns the PIN for their own handovers on or off. Turning it off is confirmed by email as well as in
/// the app, so someone else using the account can't switch it off unnoticed. Applies to their open trips at once.
/// </summary>
public sealed class SetMyHandoverPin(
    ICustomerHandoverSettingsRepository settings,
    INotificationPublisher notifications,
    TimeProvider clock)
{
    public async Task<Result<HandoverPinSettingResponse>> HandleAsync(
        string customerUserId, HandoverPinSettingRequest request, CancellationToken ct = default)
    {
        if (request.RequirePin is not { } requirePin) return Error.Validation("requirePin is required (true or false).");

        var now = clock.GetUtcNow();
        var mine = await settings.FindAsync(customerUserId, ct);
        if (mine is null)
        {
            mine = CustomerHandoverSettings.Create(customerUserId, now);
            settings.Add(mine);
        }

        var changed = mine.Set(requirePin, now);
        if (!await settings.TrySaveChangesAsync(ct)) return Error.Conflict("Your settings were changed by another request. Try again.");

        if (changed)
        {
            var (title, body) = requirePin
                ? ("Delivery PIN turned on", "Riders now need your 4-digit PIN, shown in the app, to collect your fabric and to hand over your garment. " +
                    "Your tailor needs it too when you collect in person.")
                : ("Delivery PIN turned off",
                    "Riders can now collect your fabric and hand over your garment without your PIN, and your tailor can record that you collected it. " +
                    "If this wasn't you, turn it back on in the app and change your password.");
            await notifications.NotifyUserAsync(customerUserId, "Customer", title, body, sendEmail: !requirePin, ct: ct);
        }
        return new HandoverPinSettingResponse(mine.RequirePin, mine.UpdatedAtUtc);
    }
}
