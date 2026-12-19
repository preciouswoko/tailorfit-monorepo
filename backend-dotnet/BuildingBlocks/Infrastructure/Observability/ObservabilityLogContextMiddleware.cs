using System.Diagnostics;
using System.Security.Claims;
using Serilog.Context;
using Serilog.Core;
using Serilog.Core.Enrichers;
using TailorFit.BuildingBlocks.Api;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// Pushes authenticated identity (<c>userId</c>, <c>role</c>) and search identifiers from route values
/// (<c>orderId</c>, <c>tripId</c>, <c>scanId</c>, <c>paymentReference</c>) into the Serilog <see cref="LogContext"/>
/// and the active <see cref="Activity"/> for the duration of the request.
/// Runs immediately after <c>app.UseAuthorization()</c>.
/// </summary>
public sealed class ObservabilityLogContextMiddleware(RequestDelegate next)
{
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
            return;
        }

        using (LogContext.Push(enrichers.ToArray()))
        {
            await next(context);
        }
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
