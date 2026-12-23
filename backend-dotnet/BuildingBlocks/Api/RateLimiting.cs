using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TailorFit.BuildingBlocks.Api;

/// <summary>
/// Named rate-limit policies (T41). Controllers opt in with <c>[EnableRateLimiting(RateLimits.X)]</c>. Each limit is a
/// fixed one-minute window with no queue, so a throttled caller gets 429 at once.
/// </summary>
public static class RateLimits
{
    /// <summary>Password sign-in and the emailed sign-in code, per client address (AUTH_RATE_LIMIT_PER_MINUTE, default 10).</summary>
    public const string Login = "login";

    /// <summary>Sign-up and both password-reset steps, per client address (AUTH_RATE_LIMIT_PER_MINUTE, default 10).</summary>
    public const string Account = "account";

    /// <summary>Session refresh, per client address (SESSION_RATE_LIMIT_PER_MINUTE, default 60): apps refresh often, attackers guess tokens.</summary>
    public const string Session = "session";

    /// <summary>
    /// App and portal error reports, per client address (CLIENT_ERROR_RATE_LIMIT_PER_MINUTE, default 20). Its own bucket,
    /// so a burst of errors never uses up <see cref="Session"/> and signs people out.
    /// </summary>
    public const string ClientErrors = "client-errors";

    /// <summary>
    /// Calls that start a Paystack checkout or look up a bank account (start a payment, Premium checkout, set a payout
    /// account), per signed-in user (PAYMENT_RATE_LIMIT_PER_MINUTE, default 10). Stops card-testing loops and bank
    /// account lookups by brute force.
    /// </summary>
    public const string Payments = "payments";

    /// <summary>
    /// Checking a payment's status, per signed-in user (PAYMENT_STATUS_RATE_LIMIT_PER_MINUTE, default 60). Its own bucket,
    /// because the app polls it every 2 seconds for up to a minute after checkout; it must not use up <see cref="Payments"/>.
    /// </summary>
    public const string PaymentStatus = "payment-status";

    /// <summary>
    /// Typing in a voucher code, per signed-in user (VOUCHER_RATE_LIMIT_PER_MINUTE, default 10). Stops guessing codes.
    /// </summary>
    public const string Vouchers = "vouchers";

    public const string RejectedMessage = "Too many requests. Please wait a minute and try again.";

    public static IServiceCollection AddTailorFitRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var auth = PerMinute(config, "AUTH_RATE_LIMIT_PER_MINUTE", 10);
        var session = PerMinute(config, "SESSION_RATE_LIMIT_PER_MINUTE", 60);
        var clientErrors = PerMinute(config, "CLIENT_ERROR_RATE_LIMIT_PER_MINUTE", 20);
        var payments = PerMinute(config, "PAYMENT_RATE_LIMIT_PER_MINUTE", 10);
        var paymentStatus = PerMinute(config, "PAYMENT_STATUS_RATE_LIMIT_PER_MINUTE", 60);
        var vouchers = PerMinute(config, "VOUCHER_RATE_LIMIT_PER_MINUTE", 10);

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.Headers.RetryAfter = "60";
                await context.HttpContext.Response.WriteAsJsonAsync(new { error = RejectedMessage }, ct);
            };

            options.AddPolicy(Login, http => Window($"login:{ClientAddress(http)}", auth));
            options.AddPolicy(Account, http => Window($"account:{ClientAddress(http)}", auth));
            options.AddPolicy(Session, http => Window($"session:{ClientAddress(http)}", session));
            options.AddPolicy(ClientErrors, http => Window($"client-errors:{ClientAddress(http)}", clientErrors));
            // Payment endpoints need a token, so the user id is always there; the address is only a fallback.
            options.AddPolicy(Payments, http => Window($"payments:{http.User.UserId() ?? ClientAddress(http)}", payments));
            options.AddPolicy(PaymentStatus, http => Window($"payment-status:{http.User.UserId() ?? ClientAddress(http)}", paymentStatus));
            options.AddPolicy(Vouchers, http => Window($"vouchers:{http.User.UserId() ?? ClientAddress(http)}", vouchers));
        });
    }

    private static int PerMinute(IConfiguration config, string key, int fallback) => Math.Max(1, config.GetValue(key, fallback));

    /// <summary>The address set by the forwarded-headers middleware (Caddy's entry), never a raw client header.</summary>
    private static string ClientAddress(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });
}
