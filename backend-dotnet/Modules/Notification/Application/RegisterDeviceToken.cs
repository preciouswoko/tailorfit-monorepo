using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

public sealed class RegisterDeviceToken(IDeviceTokenRepository deviceTokens)
{
    public async Task<Result<bool>> HandleAsync(string? userId, RegisterDeviceTokenRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(request.FcmToken))
            return Error.Validation();

        var existing = await deviceTokens.FindAsync(userId, request.FcmToken, ct);
        if (existing is null)
            deviceTokens.Add(DeviceToken.Register(userId, request.FcmToken, request.Platform));
        else
            existing.Refresh(request.Platform);

        await deviceTokens.SaveChangesAsync(ct);
        return true;
    }
}
