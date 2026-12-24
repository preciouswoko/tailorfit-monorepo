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

        var token = request.FcmToken.Trim();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var existing = await deviceTokens.FindByTokenAsync(token, ct);
            if (existing is null)
                deviceTokens.Add(DeviceToken.Register(userId, token, request.Platform, request.SoundEnabled));
            else if (existing.UserId == userId)
                existing.Refresh(request.Platform, request.SoundEnabled);
            else
                existing.Reassign(userId, request.Platform, request.SoundEnabled);

            if (await deviceTokens.TrySaveChangesAsync(ct))
                return true;
        }
        return true;
    }
}
