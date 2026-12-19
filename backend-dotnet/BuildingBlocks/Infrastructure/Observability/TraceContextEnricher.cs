using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>Adds W3C <c>traceId</c> and <c>spanId</c> from <see cref="Activity.Current"/> to every log event.</summary>
public sealed class TraceContextEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null) return;

        var traceId = activity.TraceId.ToString();
        var spanId = activity.SpanId.ToString();
        if (!string.IsNullOrEmpty(traceId))
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("traceId", traceId));
        if (!string.IsNullOrEmpty(spanId))
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("spanId", spanId));
    }
}
