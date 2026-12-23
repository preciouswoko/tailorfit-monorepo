using TailorFit.Modules.Identity.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T41c: how long repeated wrong passwords make the next try wait.</summary>
public class PasswordThrottleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Waits_grow_after_the_free_attempts_and_stop_at_the_maximum()
    {
        var throttle = PasswordThrottle.Start("user:1", "1");
        var now = Now;

        for (var attempt = 1; attempt < PasswordThrottle.FreeAttempts; attempt++)
        {
            Assert.Null(throttle.TryCount(now));
            Assert.Null(throttle.BlockedUntilUtc);
        }

        foreach (var seconds in new[] { 30, 60, 120, 240, 480, 900, 900 })
        {
            Assert.Null(throttle.TryCount(now));
            Assert.Equal(TimeSpan.FromSeconds(seconds), throttle.TryCount(now));
            now += TimeSpan.FromSeconds(seconds);
        }
    }

    [Fact]
    public void A_refused_try_does_not_make_the_wait_longer()
    {
        var throttle = PasswordThrottle.Start("user:1", "1");
        for (var attempt = 0; attempt < PasswordThrottle.FreeAttempts; attempt++) throttle.TryCount(Now);

        for (var attempt = 0; attempt < 20; attempt++) Assert.NotNull(throttle.TryCount(Now.AddSeconds(10)));

        Assert.Equal(PasswordThrottle.FreeAttempts, throttle.Attempts);
        Assert.Equal(Now + PasswordThrottle.FirstDelay, throttle.BlockedUntilUtc);
    }

    [Fact]
    public void The_count_starts_again_after_a_quiet_day()
    {
        var throttle = PasswordThrottle.Start("user:1", "1");
        for (var attempt = 0; attempt < PasswordThrottle.FreeAttempts; attempt++) throttle.TryCount(Now);

        Assert.Null(throttle.TryCount(Now + PasswordThrottle.ForgetAfter));

        Assert.Equal(1, throttle.Attempts);
        Assert.Null(throttle.BlockedUntilUtc);
    }
}
