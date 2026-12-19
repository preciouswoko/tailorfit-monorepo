# ADR 0003: Observability, Structured Logging, and Crash Reporting

- **Status:** Proposed
- **Date:** 2026-12-19
- **Deciders:** Precious Woko

## Context

TailorFit spans an ASP.NET Core 8 API, a serverless Python body-scan worker on Modal, and a multi-role Flutter mobile app (Customer, Tailor, Rider). Before public launch we need end-to-end request tracing, searchable structured logs, operational alerts for payments and rider dispatch, and mobile crash reporting — while strictly obeying Nigeria Data Protection Act (NDPA) rules that forbid logging personal data, credentials, handover codes, body measurements, or pre-signed URLs.

The production hosting and cloud provider decision has not yet been finalised (scheduled before T42), so telemetry cannot be coupled to a single cloud vendor's proprietary SDK or agent.

## Decision

1. **Vendor-neutral OpenTelemetry over OTLP (`backend-dotnet`):**
   - Instrument ASP.NET Core requests, outgoing HTTP calls (Paystack, Google Maps, Resend, Firebase, Modal), and PostgreSQL (`Npgsql.OpenTelemetry`) using the .NET OpenTelemetry SDK (`service.name = "tailorfit-api"`).
   - Export traces, metrics, and logs over OTLP only when `OTEL_EXPORTER_OTLP_ENDPOINT` is configured. When unset or empty (local development, CI, and tests), export nothing and incur zero start-up or runtime overhead.
   - Propagate W3C `traceparent` headers from the API to the Modal body-scan worker and back on callbacks so a single distributed trace connects both halves.
   - Expose application metrics through a single DI-managed `TailorFitMetrics` meter (`TailorFit`) built from `IMeterFactory`, using low-cardinality tags only.
   - Choose the hosted OTLP backend (e.g. Grafana Cloud, Better Stack, Axiom, Honeycomb, or self-hosted LGTM) alongside the hosting ADR before T42.

2. **Structured JSON logs with universal sink-level PII redaction (`backend-dotnet` & `services-python`):**
   - Configure instance-scoped Serilog (`AddSerilog`, never setting static `Log.Logger`) writing compact JSON to stdout so any container platform collects stdout logs cleanly.
   - Enrich every request log line with `service`, `environment`, `traceId`, `spanId`, authenticated `userId`/`role`, and route identifiers (`orderId`, `tripId`, `scanId`, `paymentReference`), plus worker log scopes for `LateOrderWorker`, `DispatchWorker`, `PayoutWorker`, and `StaleScanWorker`.
   - Enforce NDPA redaction inside a wrapping Serilog sink (`RedactingLogEventSink`) that rebuilds every `LogEvent` (message template text, structured properties, and exception text) before forwarding to **every** sink (console JSON and OTLP alike).
   - Emit stdlib compact JSON logs from the Python Modal worker carrying `scanId`, incoming `traceparent`, method, duration, and outcome, with defensive URL/token/signature redaction and zero measurement values logged.

3. **Firebase Crashlytics for mobile crash reporting (`mobile-flutter`):**
   - Use `firebase_crashlytics` because Firebase (`firebase_core` and `firebase_messaging`) is already integrated for push notifications and Crashlytics has no added vendor cost.
   - Hide Crashlytics behind a `CrashReporter` interface (`FirebaseCrashlyticsReporter` + `NoopCrashReporter`) so widget tests, debug builds (`kDebugMode`), and Android/iOS CI builds without Firebase config files continue to work without crashes.
   - Attach only the opaque user GUID and `role` on sign-in (cleared on sign-out), route templates as breadcrumbs, and sanitized non-fatal API failure reports (5xx / transport errors only; no 4xx, headers, bodies, or query strings).

4. **Local observability stack (`ops/monitoring/`):**
   - Provide an optional `monitoring` profile in `docker-compose.yml` running `grafana/otel-lgtm` (Grafana, Loki, Tempo, Prometheus) with auto-provisioned dashboards and Prometheus alert rules in `ops/monitoring/alerts.yaml`.

## Consequences

- **Positive:** Switching observability vendors when hosting is chosen requires only changing `OTEL_EXPORTER_OTLP_ENDPOINT` / `OTEL_EXPORTER_OTLP_HEADERS` — zero code changes.
- **Positive:** Redaction runs uniformly before every sink, preventing accidental PII leaks to stdout or remote log stores.
- **Positive:** CI, tests, and local development remain fast and credential-free (`OTEL_EXPORTER_OTLP_ENDPOINT` unset; Firebase config optional).
- **Trade-off:** Mobile crash telemetry lives in Firebase Crashlytics while backend telemetry lives in the OTLP backend; engineers correlate across the two using `userId` (GUID) and timestamps/route templates.
