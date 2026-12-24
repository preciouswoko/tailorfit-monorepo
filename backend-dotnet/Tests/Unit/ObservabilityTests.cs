using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Observability;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Measurement;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class ObservabilityTests
{
    private const string SampleEmail = "ada.okafor@example.ng";
    private const string SampleNgPhoneIntl = "+2348012345678";
    private const string SampleNgPhoneLocal = "08098765432";
    private const string SampleJwt =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiJ1c2VyLTEyMyIsInJvbGUiOiJDdXN0b21lciJ9.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";
    private const string SampleBearer = "Bearer super_secret_access_token_98765";
    private const string SampleSignedUrl =
        "https://r2.tailorfit.ng/uploads/u1/front.jpg?X-Amz-Algorithm=AWS4-HMAC-SHA256&X-Amz-Signature=deadbeef99887766";

    [Fact]
    public void Redaction_masks_pii_in_console_json_and_otlp_in_memory_sink_including_message_and_exception()
    {
        var jsonLines = new StringWriter();
        var otlpMirrorSink = new CapturingSink();

        using var logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.Redacted(wt => wt.Sink(new TextWriterSink(jsonLines, new CompactJsonFormatter())))
            .WriteTo.Redacted(wt => wt.Sink(otlpMirrorSink))
            .CreateLogger();

        var ex = new InvalidOperationException(
            $"Upload failed for {SampleEmail} at {SampleSignedUrl} with {SampleBearer}");

        logger.Error(
            ex,
            $"Literal PII {SampleEmail} {SampleNgPhoneIntl} {SampleNgPhoneLocal} {SampleJwt} {SampleBearer} {SampleSignedUrl} for {{orderId}} {{handoverCode}} {{waistCm}} {{Payload}}",
            "ORD-20261219-42",
            "4821",
            82.5,
            new { Email = SampleEmail, Token = SampleJwt, Note = $"Call {SampleNgPhoneIntl}" });

        var consoleOutput = jsonLines.ToString();
        Assert.NotEmpty(consoleOutput);
        // Must remain valid compact JSON.
        using (JsonDocument.Parse(consoleOutput.Trim())) { }

        var mirrored = Assert.Single(otlpMirrorSink.Events);
        var renderedOtlpMessage = mirrored.RenderMessage();
        var serializedOtlpEvent = renderedOtlpMessage
            + " " + string.Join(" ", mirrored.Properties.Select(p => $"{p.Key}={p.Value}"))
            + " " + (mirrored.Exception?.ToString() ?? string.Empty);

        foreach (var output in new[] { consoleOutput, serializedOtlpEvent })
        {
            Assert.DoesNotContain(SampleEmail, output);
            Assert.DoesNotContain(SampleNgPhoneIntl, output);
            Assert.DoesNotContain(SampleNgPhoneLocal, output);
            Assert.DoesNotContain(SampleJwt, output);
            Assert.DoesNotContain("super_secret_access_token_98765", output);
            Assert.DoesNotContain("X-Amz-Signature", output);
            Assert.DoesNotContain("deadbeef99887766", output);
            Assert.DoesNotContain("4821", output);
            Assert.DoesNotContain("82.5", output);
            Assert.Contains(PiiRedaction.Placeholder, output);
            Assert.Contains("ORD-20261219-42", output);
        }
    }

    [Theory]
    [InlineData("/api/shared-wishlists/5fY-FH6Cd86A9sa71RAfwjGU-8NUwbR5/items/DSN-1/payments", "/api/shared-wishlists/[redacted]/items/DSN-1/payments")]
    [InlineData("https://pay.example.com/w/5fY-FH6Cd86A9sa71RAfwjGU-8NUwbR5", "https://pay.example.com/w/[redacted]")]
    public void Redaction_masks_the_secret_in_wishlist_links(string input, string expected) =>
        Assert.Equal(expected, PiiRedaction.Mask(input));

    [Fact]
    public void Redaction_masks_presigned_urls_passed_as_uri_scalars()
    {
        var jsonLines = new StringWriter();
        var otlpMirrorSink = new CapturingSink();

        using var logger = new LoggerConfiguration()
            .WriteTo.Redacted(wt => wt.Sink(new TextWriterSink(jsonLines, new CompactJsonFormatter())))
            .WriteTo.Redacted(wt => wt.Sink(otlpMirrorSink))
            .CreateLogger();

        var signedUri = new Uri(SampleSignedUrl);
        logger.Information("Fetched photo from {PhotoUri} for {orderId}", signedUri, "ORD-URI-1");

        var consoleOutput = jsonLines.ToString();
        var mirrored = Assert.Single(otlpMirrorSink.Events);
        var otlpOutput = mirrored.RenderMessage() + " " + string.Join(" ", mirrored.Properties.Select(p => $"{p.Key}={p.Value}"));

        foreach (var output in new[] { consoleOutput, otlpOutput })
        {
            Assert.DoesNotContain("X-Amz-Signature", output);
            Assert.DoesNotContain("deadbeef99887766", output);
            Assert.Contains(PiiRedaction.Placeholder, output);
            Assert.Contains("ORD-URI-1", output);
        }
    }

    [Fact]
    public void Unassigned_check_excludes_rescheduled_future_trips_and_assignment_duration_starts_from_current_search()
    {
        var day0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var plan = new LegPlan("ORD-DISP-1", LegKind.Delivery, 6.45, 3.39, "Lekki", 6.52, 3.37, "Ikeja", 12_000, 300_000, 7000, "NGN");

        // 1. Trip awaiting customer and then rescheduled for 2 days later must not count as unassigned until due.
        var rescheduled = DeliveryLeg.Plan(plan, day0, awaitingCustomer: true);
        Assert.False(rescheduled.IsActivelyUnassigned(day0));

        var day2 = day0.AddDays(2);
        Assert.True(rescheduled.Reschedule(day2, day0.AddHours(1)));
        Assert.False(rescheduled.IsActivelyUnassigned(day0.AddHours(2)));
        Assert.True(rescheduled.IsActivelyUnassigned(day2));

        // 2. Active retry backoff after NoRiderFound still counts as unassigned.
        rescheduled.NoRiderFound(day2);
        Assert.True(rescheduled.IsActivelyUnassigned(day2.AddSeconds(5)));

        // 3. Rescheduled search timing starts from when the search offered, not CreatedAtUtc 2 days earlier.
        var offer1 = rescheduled.Offer("RDR-1", "usr-r1", day2.AddSeconds(30));
        Assert.True(rescheduled.IsActivelyUnassigned(day2.AddSeconds(31)));
        rescheduled.Decline(offer1.Id, "usr-r1", day2.AddSeconds(33));
        var offer2 = rescheduled.Offer("RDR-2", "usr-r2", day2.AddSeconds(34));
        var acceptedAt = day2.AddSeconds(36);
        Assert.Null(rescheduled.Accept(offer2.Id, "usr-r2", acceptedAt));
        Assert.Equal(day2.AddSeconds(30), rescheduled.SearchStartedAtForOffer(offer2.Id, rescheduled.CreatedAtUtc));
        Assert.Equal(6.0, (acceptedAt - rescheduled.SearchStartedAtForOffer(offer2.Id, rescheduled.CreatedAtUtc)).TotalSeconds, precision: 3);

        // 4. Admin reassignment starts a fresh search round so prior assignment duration is excluded.
        var reassignAt = day2.AddHours(3);
        rescheduled.Reassign(null, null, reassignAt);
        var offer3 = rescheduled.Offer("RDR-3", "usr-r3", reassignAt.AddSeconds(1));
        var acceptedAfterReassign = reassignAt.AddSeconds(4);
        Assert.Null(rescheduled.Accept(offer3.Id, "usr-r3", acceptedAfterReassign));
        Assert.Equal(reassignAt.AddSeconds(1), rescheduled.SearchStartedAtForOffer(offer3.Id, rescheduled.CreatedAtUtc));
        Assert.Equal(3.0, (acceptedAfterReassign - rescheduled.SearchStartedAtForOffer(offer3.Id, rescheduled.CreatedAtUtc)).TotalSeconds, precision: 3);
    }

    [Fact]
    public async Task Order_timeline_request_enriches_logs_with_order_id_user_id_role_and_trace_context()
    {
        var jsonLines = new StringWriter();
        using var serilogLogger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("service", ObservabilityExtensions.ServiceName)
            .Enrich.With<TraceContextEnricher>()
            .WriteTo.Redacted(wt => wt.Sink(new TextWriterSink(jsonLines, new CompactJsonFormatter())))
            .CreateLogger();

        using var loggerFactory = LoggerFactory.Create(b => b.AddSerilog(serilogLogger, dispose: false));
        var handlerLogger = loggerFactory.CreateLogger("OrderTimelineTest");

        var middleware = new ObservabilityLogContextMiddleware(_ =>
        {
            handlerLogger.LogInformation("Loaded order timeline");
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Path = "/api/orders/ORD-778899/timeline";
        context.Request.RouteValues = new RouteValueDictionary { ["orderId"] = "ORD-778899" };
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "usr-guid-001"),
            new Claim(ClaimTypes.Role, "Customer")
        ], "Bearer"));

        using var activity = new Activity("GET /api/orders/{orderId}/timeline").SetIdFormat(ActivityIdFormat.W3C).Start();
        await middleware.InvokeAsync(context);

        using var doc = JsonDocument.Parse(jsonLines.ToString().Trim());
        var root = doc.RootElement;
        Assert.Equal("ORD-778899", root.GetProperty("orderId").GetString());
        Assert.Equal("usr-guid-001", root.GetProperty("userId").GetString());
        Assert.Equal("Customer", root.GetProperty("role").GetString());
        Assert.Equal(activity.TraceId.ToString(), root.GetProperty("traceId").GetString());
        Assert.Equal(activity.SpanId.ToString(), root.GetProperty("spanId").GetString());
        Assert.Equal("ORD-778899", activity.GetTagItem("tailorfit.order_id"));
    }

    [Fact]
    public async Task Failed_payment_verify_increments_payments_failed_metric_with_verify_stage()
    {
        using var provider = new ServiceCollection().AddMetrics().AddSingleton<TailorFitMetrics>().BuildServiceProvider();
        var metrics = provider.GetRequiredService<TailorFitMetrics>();

        var failedMeasurements = new List<(long Value, string? Stage)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter, metrics.Meter))
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
        {
            if (instrument.Name == "tailorfit.payments.failed")
            {
                string? stage = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == "stage") stage = tag.Value?.ToString();
                }
                failedMeasurements.Add((measurement, stage));
            }
        });
        listener.Start();

        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var payment = Payment.Start("ORD-METRIC-1", "usr-1", "paystack", 500_000, "NGN", now, 0, null);
        var repo = new InMemoryPaymentRepository(payment);
        var fakePaystack = new FailingVerifyPaymentProvider();
        var settle = new SettlePayment(
            repo,
            fakePaystack,
            new StubOrderWorkflow(),
            new NoopNotificationPublisher(),
            escrow: null!,
            TimeProvider.System,
            NullLogger<SettlePayment>.Instance,
            metrics);

        var result = await settle.HandleAsync(payment.Reference);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unavailable, result.Error!.Kind);
        var recorded = Assert.Single(failedMeasurements);
        Assert.Equal(1L, recorded.Value);
        Assert.Equal(TailorFitMetrics.PaymentStages.Verify, recorded.Stage);
    }

    [Fact]
    public void Metrics_instruments_record_dispatch_scan_and_late_order_values_in_isolation()
    {
        using var provider = new ServiceCollection().AddMetrics().AddSingleton<TailorFitMetrics>().BuildServiceProvider();
        var metrics = provider.GetRequiredService<TailorFitMetrics>();

        long offersExpired = 0;
        long scansFailed = 0;
        long ordersLate = 0;
        int? unassignedObserved = null;
        var assignmentDurations = new List<(double Value, string? Kind)>();

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter, metrics.Meter))
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            switch (instrument.Name)
            {
                case "tailorfit.dispatch.offers.expired": offersExpired += measurement; break;
                case "tailorfit.scans.failed": scansFailed += measurement; break;
                case "tailorfit.orders.late": ordersLate += measurement; break;
            }
        });
        listener.SetMeasurementEventCallback<int>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == "tailorfit.dispatch.unassigned") unassignedObserved = measurement;
        });
        listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, _) =>
        {
            if (instrument.Name == "tailorfit.dispatch.assignment.duration")
            {
                string? kind = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == "kind") kind = tag.Value?.ToString();
                }
                assignmentDurations.Add((measurement, kind));
            }
        });
        listener.Start();

        metrics.RecordDispatchAssignmentDuration("Delivery", 3.4);
        metrics.SetUnassignedTrips(4);
        metrics.RecordDispatchOfferExpired();
        metrics.RecordScanFailed();
        metrics.RecordOrderLate();
        listener.RecordObservableInstruments();

        Assert.Equal(1, offersExpired);
        Assert.Equal(1, scansFailed);
        Assert.Equal(1, ordersLate);
        Assert.Equal(4, unassignedObserved);
        var dur = Assert.Single(assignmentDurations);
        Assert.Equal(3.4, dur.Value, precision: 3);
        Assert.Equal("Delivery", dur.Kind);
    }

    [Fact]
    public void Empty_otlp_endpoint_is_treated_as_unset_and_query_strings_are_stripped()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "   " })
            .Build();

        using var logger = ObservabilityExtensions
            .ConfigureLogger(new LoggerConfiguration(), config, "Testing", otlpEndpoint: "   ")
            .CreateLogger();

        Assert.NotNull(logger);
        var stripped = ObservabilityExtensions.StripQueryString(new Uri(SampleSignedUrl));
        Assert.Equal("https://r2.tailorfit.ng/uploads/u1/front.jpg", stripped);
        Assert.DoesNotContain("X-Amz-Signature", stripped);
    }

    [Fact]
    public void Traced_addresses_never_carry_map_coordinates()
    {
        var traced = ObservabilityExtensions.TraceUrl(
            new Uri("https://osrm.example/route/v1/driving/3.351500,6.601800;-3.421900,6.428100?overview=false"));

        Assert.Equal("https://osrm.example/route/v1/driving/[redacted];[redacted]", traced);
    }

    [Fact]
    public async Task Modal_scan_client_propagates_w3c_traceparent_header_and_never_sends_the_user_id()
    {
        string? capturedTraceparent = null;
        string? capturedBody = null;
        var handler = new CapturingHttpHandler(req =>
        {
            if (req.Headers.TryGetValues("traceparent", out var values))
                capturedTraceparent = values.FirstOrDefault();
            capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MODAL_SCAN_ENDPOINT"] = "https://modal.tailorfit.test/scan",
                ["MODAL_API_TOKEN"] = "modal-secret",
                ["API_PUBLIC_URL"] = "https://api.tailorfit.test"
            })
            .Build();

        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(config)
            .AddMeasurementModule()
            .AddSingleton<IHttpClientFactory>(new SingleHandlerHttpClientFactory(handler))
            .BuildServiceProvider();
        var client = services.GetRequiredService<IScanWorkerClient>();
        using var activity = new Activity("DispatchScan").SetIdFormat(ActivityIdFormat.W3C).Start();

        var errorStatus = await client.DispatchAsync(
            new ScanWorkRequest("SCN-1", 172, null, "https://r2.test/f.jpg", "https://r2.test/s.jpg"));

        Assert.Null(errorStatus);
        Assert.Equal(activity.Id, capturedTraceparent);
        Assert.Contains("\"scan_id\":\"SCN-1\"", capturedBody);
        Assert.DoesNotContain("user", capturedBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Expected_empty_state_get_404_routes_are_not_recorded_as_system_errors()
    {
        var recorded = new List<SystemErrorRecord>();
        var services = new ServiceCollection()
            .AddSingleton<ISystemErrorSink>(new RecordingSystemErrorSink(recorded))
            .BuildServiceProvider();

        async Task RunAsync(string method, string routeTemplate, int statusCode)
        {
            var middleware = new ObservabilityLogContextMiddleware(ctx =>
            {
                ctx.Response.StatusCode = statusCode;
                return Task.CompletedTask;
            });
            var ctx = new DefaultHttpContext { RequestServices = services };
            ctx.Request.Method = method;
            ctx.Request.Path = "/" + routeTemplate.TrimStart('/');
            ctx.SetEndpoint(new RouteEndpoint(
                _ => Task.CompletedTask,
                RoutePatternFactory.Parse(routeTemplate),
                order: 0,
                EndpointMetadataCollection.Empty,
                displayName: routeTemplate));
            await middleware.InvokeAsync(ctx);
        }

        await RunAsync("GET", "api/riders/me", StatusCodes.Status404NotFound);
        await RunAsync("GET", "api/tailors/me", StatusCodes.Status404NotFound);
        await RunAsync("GET", "api/tailors/me/designs", StatusCodes.Status404NotFound);
        await RunAsync("GET", "api/payouts/account", StatusCodes.Status404NotFound);
        await RunAsync("GET", "api/compliance/me/kyc", StatusCodes.Status404NotFound);
        Assert.Empty(recorded);

        await RunAsync("POST", "api/riders/me/online", StatusCodes.Status404NotFound);
        await RunAsync("GET", "api/orders/{orderId}", StatusCodes.Status404NotFound);
        Assert.Equal(2, recorded.Count);
    }

    private sealed class RecordingSystemErrorSink(List<SystemErrorRecord> records) : ISystemErrorSink
    {
        public Task RecordAsync(SystemErrorRecord record, CancellationToken ct = default)
        {
            records.Add(record);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private sealed class TextWriterSink(TextWriter writer, Serilog.Formatting.ITextFormatter formatter) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => formatter.Format(logEvent, writer);
    }

    private sealed class InMemoryPaymentRepository(Payment payment) : IPaymentRepository
    {
        public Task<Payment?> FindByReferenceAsync(string reference, CancellationToken ct = default) =>
            Task.FromResult(payment.Reference == reference ? payment : null);
        public Task<IReadOnlyList<Payment>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Payment>>([payment]);
        public Task<bool> HasSucceededAsync(string orderId, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Payment>> ListSucceededSinceAsync(DateTimeOffset since, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Payment>>([]);
        public void Add(Payment p) { }
        public void Add(LedgerTransaction transaction) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class FailingVerifyPaymentProvider : IPaymentProvider
    {
        public string Name => "paystack";
        public bool IsConfigured => true;
        public Task<ProviderCheckout?> StartCheckoutAsync(ProviderCheckoutRequest request, CancellationToken ct = default) =>
            Task.FromResult<ProviderCheckout?>(null);
        public Task<ProviderTransaction?> VerifyAsync(string reference, CancellationToken ct = default) =>
            Task.FromResult<ProviderTransaction?>(null);
        public bool IsValidWebhook(ReadOnlySpan<byte> rawBody, string? signature) => false;
        public ProviderWebhookEvent? ReadWebhook(ReadOnlySpan<byte> rawBody) => null;
        public Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken ct = default) =>
            Task.FromResult(new ProviderRefundResult(ProviderOutcome.Failed, null, "refused"));
        public Task<ProviderRefundResult> GetRefundAsync(string providerRefundId, CancellationToken ct = default) =>
            Task.FromResult(new ProviderRefundResult(ProviderOutcome.Failed, providerRefundId, "refused"));
    }

    private sealed class StubOrderWorkflow : IOrderWorkflow
    {
        public Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(string orderId, string toStatus, string? reason = null, CancellationToken ct = default) =>
            Task.FromResult<Result<OrderTimelineResponse>>(Error.NotFound());
        public Task<Result<OrderTimelineResponse>> ApplyRiderHandoverAsync(string orderId, string toStatus, string riderUserId, CancellationToken ct = default) =>
            Task.FromResult<Result<OrderTimelineResponse>>(Error.NotFound());
        public Task<OrderPaymentInfo?> FindForPaymentAsync(string orderId, CancellationToken ct = default) =>
            Task.FromResult<OrderPaymentInfo?>(null);
        public Task<IReadOnlyList<OrderPaymentInfo>> FindManyForPaymentAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrderPaymentInfo>>([]);
        public Task<IReadOnlyList<string>> ListDeliveredBeforeAsync(DateTimeOffset deliveredBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default) =>
            Task.FromResult<Result<bool>>(true);
        public Task<Result<bool>> RemoveRiderAsync(string orderId, string riderUserId, CancellationToken ct = default) =>
            Task.FromResult<Result<bool>>(true);
        public Task<OrderDispatchInfo?> FindForDispatchAsync(string orderId, CancellationToken ct = default) =>
            Task.FromResult<OrderDispatchInfo?>(null);
        public Task<OrderStopAddresses?> FindStopAddressesAsync(string orderId, CancellationToken ct = default) =>
            Task.FromResult<OrderStopAddresses?>(null);
        public Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(string customerUserId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());

        public Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class NoopNotificationPublisher : INotificationPublisher
    {
        public Task NotifyRoleAsync(string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class CapturingHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
