using TailorFit.Modules.Riders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class RiderPresenceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_rider_is_quiet_only_after_the_timeout_since_their_last_sign_of_life()
    {
        var rider = VerifiedRider();
        rider.GoOnline(Start, DateOnly.FromDateTime(Start.UtcDateTime));

        Assert.False(rider.HasGoneQuiet(Start + RiderProfile.PresenceTimeout));
        Assert.True(rider.HasGoneQuiet(Start + RiderProfile.PresenceTimeout + TimeSpan.FromSeconds(1)));

        rider.RecordLocation(Start + TimeSpan.FromMinutes(1));
        Assert.False(rider.HasGoneQuiet(Start + RiderProfile.PresenceTimeout + TimeSpan.FromSeconds(1)));

        rider.GoOffline(Start + TimeSpan.FromMinutes(10));
        Assert.False(rider.HasGoneQuiet(Start + TimeSpan.FromHours(1)));
    }

    private static RiderProfile VerifiedRider()
    {
        var rider = RiderProfile.Create(
            "USR-rider", new RiderDetails(VehicleType.Motorcycle, "LSD-123-AA", "LIC-12345", new DateOnly(2030, 1, 1), "Lagos", "NG"), Start);
        foreach (var type in RiderKycRules.Required) rider.AddDocument(type, "image/jpeg", Start);
        rider.SubmitForVerification(Start, DateOnly.FromDateTime(Start.UtcDateTime));
        rider.Verify(Start);
        return rider;
    }
}
