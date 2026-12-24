global using TailorFit.BuildingBlocks.Infrastructure.Observability;

using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Sinks.OpenTelemetry;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// Wires structured JSON logging (Serilog, instance-scoped with no static <see cref="Log.Logger"/>),
/// PII redaction across every sink, OpenTelemetry traces/metrics over OTLP when configured,
/// and global exception + request logging via <see cref="IStartupFilter"/>.
/// </summary>
public static partial class ObservabilityExtensions
{
    public const string ServiceName = "tailorfit-api";

    public static WebApplicationBuilder AddTailorFitObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddMetrics();
        builder.Services.TryAddSingleton<TailorFitMetrics>();
        builder.Services.AddTransient<IStartupFilter, ObservabilityStartupFilter>();

        var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        var otlpProtocol = builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"];
        var hasOtlp = !string.IsNullOrWhiteSpace(otlpEndpoint);

        // Instance-scoped Serilog registration: never touches Log.Logger so multiple test hosts run safely.
        builder.Services.AddSerilog((_, lc) =>
            ConfigureLogger(lc, builder.Configuration, builder.Environment.EnvironmentName, otlpEndpoint, otlpProtocol));

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(ServiceName)
                .AddAttributes(new KeyValuePair<string, object>[]
                {
                    new("deployment.environment", builder.Environment.EnvironmentName)
                }))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(opt =>
                    {
                        opt.Filter = ctx => !ctx.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase);
                        opt.RecordException = false;
                        opt.EnrichWithHttpResponse = (activity, _) =>
                        {
                            if (activity.GetTagItem("url.path") is string path)
                                activity.SetTag("url.path", PiiRedaction.Mask(path));
                        };
                    })
                    .AddHttpClientInstrumentation(opt =>
                    {
                        opt.RecordException = false;
                        opt.EnrichWithHttpRequestMessage = (activity, request) =>
                        {
                            if (request.RequestUri is not null)
                            {
                                activity.SetTag("url.full", TraceUrl(request.RequestUri));
                                activity.SetTag("url.query", null);
                            }
                        };
                    })
                    .AddNpgsql();

                if (hasOtlp)
                {
                    tracing.AddOtlpExporter(opt => ConfigureOtlp(opt, otlpEndpoint!, otlpProtocol));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(TailorFitMetrics.MeterName)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();

                if (hasOtlp)
                {
                    metrics.AddOtlpExporter(opt => ConfigureOtlp(opt, otlpEndpoint!, otlpProtocol));
                }
            });

        return builder;
    }

    /// <summary>
    /// Adds authenticated user and route-id log context enrichment.
    /// Must be called immediately after <c>app.UseAuthorization()</c>.
    /// </summary>
    public static WebApplication UseTailorFitObservability(this WebApplication app)
    {
        app.UseMiddleware<ObservabilityLogContextMiddleware>();
        return app;
    }

    public static LoggerConfiguration ConfigureLogger(
        LoggerConfiguration lc,
        IConfiguration config,
        string environmentName,
        string? otlpEndpoint = null,
        string? otlpProtocol = null)
    {
        var minLevel = ParseLogLevel(
            config["LOG_LEVEL"]
            ?? config["Serilog:MinimumLevel:Default"]
            ?? config["Logging:LogLevel:Default"]);

        lc.MinimumLevel.Is(minLevel)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("service", ServiceName)
            .Enrich.WithProperty("environment", environmentName)
            .Enrich.With<TraceContextEnricher>()
            .WriteTo.Redacted(wt => wt.Console(new CompactJsonFormatter()));

        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            lc.WriteTo.Redacted(wt => wt.OpenTelemetry(options =>
            {
                options.Endpoint = otlpEndpoint.Trim();
                options.Protocol = IsHttpProtobuf(otlpProtocol, otlpEndpoint)
                    ? OtlpProtocol.HttpProtobuf
                    : OtlpProtocol.Grpc;
                options.ResourceAttributes = new Dictionary<string, object>
                {
                    ["service.name"] = ServiceName,
                    ["deployment.environment"] = environmentName
                };
                options.IncludedData = IncludedData.MessageTemplateTextAttribute
                    | IncludedData.TraceIdField
                    | IncludedData.SpanIdField;
            }));
        }

        return lc;
    }

    public static string StripQueryString(Uri uri) => uri.GetLeftPart(UriPartial.Path);

    /// <summary>The address recorded on a trace: no query string, and no map coordinates (some route servers take them in the path).</summary>
    public static string TraceUrl(Uri uri) => CoordinatePair().Replace(StripQueryString(uri), PiiRedaction.Placeholder);

    [GeneratedRegex(@"-?\d{1,3}\.\d{3,},-?\d{1,3}\.\d{3,}")]
    private static partial Regex CoordinatePair();

    private static void ConfigureOtlp(OtlpExporterOptions options, string endpoint, string? protocol)
    {
        options.Endpoint = new Uri(endpoint.Trim());
        options.Protocol = IsHttpProtobuf(protocol, endpoint)
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;
    }

    private static bool IsHttpProtobuf(string? protocol, string endpoint) =>
        string.Equals(protocol?.Trim(), "http/protobuf", StringComparison.OrdinalIgnoreCase)
        || endpoint.Contains(":4318", StringComparison.Ordinal);

    private static LogEventLevel ParseLogLevel(string? raw) =>
        Enum.TryParse<LogEventLevel>(raw?.Trim(), ignoreCase: true, out var parsed)
            ? parsed
            : LogEventLevel.Information;
}

/// <summary>
/// Registers the global exception handler and Serilog request logging at the very front of the middleware pipeline,
/// before authentication/CORS, while keeping <c>Program.cs</c> to two lines.
/// </summary>
internal sealed class ObservabilityStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseExceptionHandler(errorApp =>
        {
            errorApp.Run(async context =>
            {
                var feature = context.Features.Get<IExceptionHandlerPathFeature>();
                var traceId = Activity.Current?.TraceId.ToString();
                if (string.IsNullOrEmpty(traceId) || traceId == "00000000000000000000000000000000")
                    traceId = context.TraceIdentifier;

                var routeTemplate = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
                    ?? feature?.Path
                    ?? context.Request.Path.Value
                    ?? "/";

                var logger = context.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("TailorFit.GlobalExceptionHandler");

                if (feature?.Error is not null)
                {
                    logger.LogError(
                        feature.Error,
                        "Unhandled exception on {RequestMethod} {RouteTemplate} (traceId {TraceId})",
                        context.Request.Method,
                        routeTemplate,
                        traceId);

                    var sink = context.RequestServices.GetService<ISystemErrorSink>();
                    if (sink is not null)
                    {
                        context.Items["tf_error_logged"] = true;
                        var email = context.User.FindFirstValue(ClaimTypes.Email)
                            ?? context.User.FindFirstValue("email")
                            ?? context.Items["tf_auth_attempt_email"] as string;
                        await sink.RecordAsync(new SystemErrorRecord(
                            Source: "Api",
                            Severity: "Error",
                            StatusCode: StatusCodes.Status500InternalServerError,
                            Method: context.Request.Method,
                            Route: routeTemplate,
                            ErrorType: feature.Error.GetType().Name,
                            Message: PiiRedaction.Mask(feature.Error.Message),
                            TraceId: traceId,
                            UserId: context.User.UserId(),
                            UserEmail: email,
                            UserRole: context.User.FindFirstValue(ClaimTypes.Role),
                            Platform: context.Request.Headers.UserAgent.ToString(),
                            AppVersion: null), context.RequestAborted);
                    }
                }

                if (context.Response.HasStarted) return;

                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                    title = "An unexpected error occurred.",
                    status = StatusCodes.Status500InternalServerError,
                    error = "An unexpected error occurred.",
                    traceId
                });
            });
        });

        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RouteTemplate} responded {StatusCode} in {Elapsed:0.0000} ms";
            options.GetLevel = (httpContext, _, ex) =>
            {
                if (httpContext.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
                    return LogEventLevel.Verbose;
                if (ex is not null || httpContext.Response.StatusCode >= 500)
                    return LogEventLevel.Error;
                if (httpContext.Response.StatusCode >= 400)
                    return LogEventLevel.Warning;
                return LogEventLevel.Information;
            };
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                var routeTemplate = (httpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
                    ?? httpContext.Request.Path.Value
                    ?? "/";
                diagnosticContext.Set("RouteTemplate", routeTemplate);

                var userId = httpContext.User.UserId();
                var role = httpContext.User.FindFirstValue(ClaimTypes.Role);
                if (!string.IsNullOrWhiteSpace(userId)) diagnosticContext.Set("userId", userId);
                if (!string.IsNullOrWhiteSpace(role)) diagnosticContext.Set("role", role);

                if (ObservabilityLogContextMiddleware.TryGetRouteValue(httpContext, "orderId") is { } orderId)
                    diagnosticContext.Set("orderId", orderId);
                if (ObservabilityLogContextMiddleware.TryGetRouteValue(httpContext, "tripId") is { } tripId)
                    diagnosticContext.Set("tripId", tripId);
                if (ObservabilityLogContextMiddleware.TryGetRouteValue(httpContext, "scanId") is { } scanId)
                    diagnosticContext.Set("scanId", scanId);
                if (ObservabilityLogContextMiddleware.TryGetRouteValue(httpContext, "paymentReference") is { } paymentRef)
                    diagnosticContext.Set("paymentReference", paymentRef);
                else if (httpContext.Request.Path.StartsWithSegments("/api/payments", StringComparison.OrdinalIgnoreCase) &&
                         ObservabilityLogContextMiddleware.TryGetRouteValue(httpContext, "reference") is { } payRef)
                    diagnosticContext.Set("paymentReference", payRef);
            };
        });

        next(app);
    };
}
