using System.Diagnostics;
using System.Security.Claims;
using Serilog.Context;
using Serilog.Core;
using Serilog.Core.Enrichers;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// Pushes authenticated identity (<c>userId</c>, <c>role</c>) and search identifiers from route values
/// (<c>orderId</c>, <c>tripId</c>, <c>scanId</c>, <c>paymentReference</c>) into the Serilog <see cref="LogContext"/>
/// and the active <see cref="Activity"/> for the duration of the request.
/// Also records API error responses (4xx/5xx) to <see cref="ISystemErrorSink"/> for the Admin Error Logs dashboard.
/// Runs immediately after <c>app.UseAuthorization()</c>.
/// </summary>
public sealed class ObservabilityLogContextMiddleware(RequestDelegate next)
{
    // Expected empty-state GET existence checks where 404 simply means the user
    // has not created their profile, payout account, or KYC record yet.
    private static readonly HashSet<string> ExpectedEmptyStateGetRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "api/riders/me",
        "api/tailors/me",
        "api/tailors/me/designs",
        "api/payouts/account",
        "api/compliance/me/kyc",
        "api/orders/{orderId}/review"
    };

    public async Task InvokeAsync(HttpContext context)
    {
        var enrichers = new List<ILogEventEnricher>(6);
        var activity = Activity.Current;

        var userId = context.User.UserId();
        var role = context.User.FindFirstValue(ClaimTypes.Role);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            enrichers.Add(new PropertyEnricher("userId", userId));
            activity?.SetTag("tailorfit.user_id", userId);
        }
        if (!string.IsNullOrWhiteSpace(role))
        {
            enrichers.Add(new PropertyEnricher("role", role));
            activity?.SetTag("tailorfit.role", role);
        }

        AddRouteId(context, enrichers, activity, "orderId", "tailorfit.order_id", "orderId");
        AddRouteId(context, enrichers, activity, "tripId", "tailorfit.trip_id", "tripId");
        AddRouteId(context, enrichers, activity, "scanId", "tailorfit.scan_id", "scanId");
        AddRouteId(context, enrichers, activity, "paymentReference", "tailorfit.payment_reference", "paymentReference", "reference");

        if (enrichers.Count == 0)
        {
            await next(context);
        }
        else
        {
            using (LogContext.Push(enrichers.ToArray()))
            {
                await next(context);
            }
        }

        await RecordHttpErrorIfNeededAsync(context, userId, role);
    }

    private static async Task RecordHttpErrorIfNeededAsync(HttpContext context, string? userId, string? role)
    {
        var status = context.Response.StatusCode;
        if (status < 400 || context.Items.ContainsKey("tf_error_logged")) return;

        // Throttled calls and paths that match no endpoint (bots scanning the host) must not cost a database write each.
        if (status == StatusCodes.Status429TooManyRequests || context.GetEndpoint() is not RouteEndpoint endpoint) return;

        var path = context.Request.Path.Value ?? "/";
        if (path.Equals("/health", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/client-errors", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var routeTemplate = endpoint.RoutePattern.RawText ?? path;
        if (status == StatusCodes.Status404NotFound &&
            HttpMethods.IsGet(context.Request.Method) &&
            ExpectedEmptyStateGetRoutes.Contains(routeTemplate.TrimStart('/')))
        {
            return;
        }

        var sink = context.RequestServices.GetService<ISystemErrorSink>();
        if (sink is null) return;
        var traceId = Activity.Current?.TraceId.ToString();
        if (string.IsNullOrEmpty(traceId) || traceId == "00000000000000000000000000000000")
            traceId = context.TraceIdentifier;

        var email = context.User.FindFirstValue(ClaimTypes.Email)
            ?? context.User.FindFirstValue("email")
            ?? context.Items["tf_auth_attempt_email"] as string;
        var rawMessage = context.Items["tf_error_message"] as string
            ?? $"HTTP {status} on {context.Request.Method} {routeTemplate}";

        await sink.RecordAsync(new SystemErrorRecord(
            Source: "Api",
            Severity: status >= 500 ? "Error" : "Warning",
            StatusCode: status,
            Method: context.Request.Method,
            Route: routeTemplate,
            ErrorType: $"Http{status}",
            Message: rawMessage,
            TraceId: traceId,
            UserId: userId,
            UserEmail: email,
            UserRole: role,
            Platform: context.Request.Headers.UserAgent.ToString(),
            AppVersion: null), context.RequestAborted);
    }

    internal static string? TryGetRouteValue(HttpContext context, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (context.Request.RouteValues.TryGetValue(key, out var raw) &&
                raw?.ToString() is { Length: > 0 } value)
            {
                return value;
            }
        }
        return null;
    }

    private static void AddRouteId(
        HttpContext context,
        List<ILogEventEnricher> enrichers,
        Activity? activity,
        string propertyName,
        string tagName,
        params string[] routeKeys)
    {
        var value = TryGetRouteValue(context, routeKeys);
        if (value is null) return;

        // Avoid tagging unrelated routes that happen to use a generic "reference" route param.
        if (propertyName == "paymentReference" &&
            !context.Request.Path.StartsWithSegments("/api/payments", StringComparison.OrdinalIgnoreCase) &&
            !context.Request.RouteValues.ContainsKey("paymentReference"))
        {
            return;
        }

        enrichers.Add(new PropertyEnricher(propertyName, value));
        activity?.SetTag(tagName, value);
    }
}
