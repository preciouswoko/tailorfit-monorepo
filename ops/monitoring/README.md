# TailorFit Monitoring & Alerting

TailorFit exports backend traces, metrics, and redacted structured logs over standard **OpenTelemetry (OTLP)** so telemetry is never locked to a single hosting vendor (see [ADR 0003](../../docs/adr/0003-observability.md)).

## Running locally

Start the full stack with the local Grafana + Loki + Tempo + Prometheus container (`grafana/otel-lgtm`):

```bash
docker compose --profile monitoring up
```

- **Grafana:** http://localhost:3000 (default login `admin` / `admin` in `grafana/otel-lgtm`)
- **TailorFit Overview dashboard:** auto-loaded under **Dashboards → TailorFit → TailorFit Overview**
- **Traces (Tempo):** Explore → Tempo → search by `service.name = "tailorfit-api"` or tag `tailorfit.order_id = "ORD-..."`
- **Logs (Loki):** Explore → Loki → `{service_name="tailorfit-api"} | json | orderId="ORD-..."`

Running plain `docker compose up` (without `--profile monitoring`) does not start `lgtm`, leaves `OTEL_EXPORTER_OTLP_ENDPOINT` unset, and adds zero export overhead.

## Alert runbook (`ops/monitoring/alerts.yaml`)

| Alert | Trigger | What it means | First thing to check |
|---|---|---|---|
| **PaymentFailuresHigh** | `> 3` `tailorfit.payments.failed` in 15m (`initialise`, `verify`, `webhook_signature`) | Customers cannot start checkout, Paystack verification is failing, or webhook signatures are invalid. | 1. Check the **Paystack dashboard** status and API logs.<br>2. Filter Loki logs by `stage` / `paymentReference` to see whether failures are `initialise`, `verify`, or `webhook_signature` (wrong `PAYSTACK_SECRET_KEY`).<br>3. Verify `PAYSTACK_SECRET_KEY` and `PAYMENT_CALLBACK_URL` in production secrets. |
| **PayoutTransferFailed** | Any `payout_transfer` or `refund` failure (`for: 0m`) | A tailor/rider payout or customer refund failed or Paystack was unreachable; money may be stuck. | 1. Check the **Admin Portal → Payouts** queue and **Paystack Transfers** balance/OTP setting (Transfer OTP must be disabled for automated payouts).<br>2. If failures are systemic, toggle the **Payout Freeze switch** (T24) from the admin portal while investigating.<br>3. Search logs by `orderId` or `payoutId` / `refundId` before retrying. |
| **DispatchSlow** | p95 `tailorfit.dispatch.assignment.duration` > 5s over 15m | Rider assignment is missing the 5-second dispatch target. | 1. Check **Admin Portal → Dispatch** for online riders in the affected city/zone.<br>2. Check Redis health (`rider_locations` geo index) and `tailorfit.dispatch.offers.expired` for riders ignoring offers.<br>3. Inspect Tempo traces for slow `DispatchSweep` or DB queries. |
| **TripsUnassigned** | `tailorfit.dispatch.unassigned > 0` for 10m | One or more trips have been searching for a rider continuously for 10+ minutes. | 1. Open **Admin Portal → Dispatch** to see which orders/areas have no nearby online riders.<br>2. Contact active riders in that area or use manual reassignment from the dispatch screen.<br>3. Confirm riders' guarantor/KYC clearance and location pings are arriving. |
| **ApiErrorRateHigh** | 5xx > 2% of requests over 10m | Unhandled server errors or upstream outages are affecting API traffic. | 1. Open Tempo traces filtered by `http.response.status_code >= 500` to identify the failing route template.<br>2. Search Loki by the failing `traceId` from error responses or logs.<br>3. Check PostgreSQL and Redis connectivity and recent deployments. |
| **ScansFailing** | `> 5` `tailorfit.scans.failed` in 30m | Body scans are failing in the Modal worker or timing out in `StaleScanWorker`. | 1. Inspect **Modal worker logs** (JSON lines filtered by `scanId` and `outcome="failed"`).<br>2. Confirm `MODAL_SCAN_ENDPOINT`, `MODAL_API_TOKEN`, `MODAL_WEBHOOK_HMAC_SECRET`, and `ALLOWED_CALLBACK_ORIGIN` match.<br>3. Check R2 pre-signed URL access and worker cold-start timeouts. |

## Production environment variables

### Backend API (`backend-dotnet`)
- `OTEL_EXPORTER_OTLP_ENDPOINT` — OTLP collector URL (e.g. `https://otlp-gateway-...` or `http://collector:4317`). Leave unset or blank to disable OTLP export.
- `OTEL_EXPORTER_OTLP_PROTOCOL` — `grpc` (default for `:4317`) or `http/protobuf` (for `:4318` / HTTPS gateways).
- `OTEL_EXPORTER_OTLP_HEADERS` — Optional auth headers required by the chosen OTLP backend (e.g. `Authorization=Basic ...`), read natively by the OpenTelemetry SDK.
- `LOG_LEVEL` — Optional default Serilog level (`Information` by default; EF Core SQL stays at `Warning`).

### Mobile app (`mobile-flutter`)
- Android release builds: supply `mobile-flutter/android/app/google-services.json` (git-ignored) so the Google Services & Firebase Crashlytics Gradle plugins activate and upload R8 mapping files.
- iOS release builds: supply `mobile-flutter/ios/Runner/GoogleService-Info.plist` (git-ignored) so the `Upload Crashlytics Symbols` Xcode build phase uploads dSYMs.
- Never commit Firebase credential files or secrets to the repository.

### Python scan worker (`services-python`)
- Logs compact JSON to stdout with `scanId` and incoming W3C `traceparent` automatically; no extra environment variables are required.
