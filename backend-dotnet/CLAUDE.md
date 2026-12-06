# backend-dotnet (ASP.NET Core 8 + EF Core + JWT + SignalR)
- Keep endpoints aligned with `../contracts/openapi.yaml`.
- All endpoints require `[Authorize]` except `/health`, HMAC-verified `/api/scans/{id}/complete`, and the auth endpoints that carry their own proof: `/api/auth/register`, `/api/auth/login` (password), `/api/auth/refresh` (refresh token), `/api/auth/password-reset/request` (always 202, reveals nothing) and `/api/auth/password-reset/confirm` (reset token), `/api/auth/login/verify` (emailed sign-in code), the signed `/api/payments/paystack/webhook` (HMAC-SHA512 with `PAYSTACK_SECRET_KEY`, fails closed), and the read-only `GET /api/legal/documents/current` (public terms text shown before sign-up).
- Access tokens last 15 minutes; clients renew them with the refresh token (rotated on every use, reuse revokes the session).
- Admin actions require `[Authorize(Roles = "Admin")]`.
- `TailorFitHub` derives `userId` and `role` from JWT claims in `OnConnectedAsync`.
- Run `dotnet test TailorFit.sln` after changes.

## Upgrading a database created before migrations
A local database created by `EnsureCreated()` has the tables but no `__EFMigrationsHistory`, so `Migrate()` fails. Local only: reset it with `docker compose down -v` (or drop the Postgres volume) and start again.

## Layout (modular monolith, see docs/standards/01-aspnet-core.md)
```
Program.cs                      host: wires building blocks and modules
BuildingBlocks/                 shared, knows no module
  Application/                  Result/Error, IObjectStorage, IRoutePlanner (road routes; Google Routes API behind it)
  Infrastructure/               TailorFitDbContext (applies each module's entity configurations), R2 storage
  Api/                          Error -> HTTP mapping, claim helpers
Modules/<Name>/
  Domain/                       entities and rules; no EF Core, no ASP.NET
  Application/                  one class per use case + the abstractions it needs
  Infrastructure/               EF configurations, repositories, external clients
  Contracts/                    request/response records and interfaces other modules may use
  Api/                          thin controllers: read the request, call a use case, map the result
  <Name>Module.cs               DI registration
Migrations/                     one shared migration history
Tests/Architecture/             fail the build on layer or module boundary violations
```
Modules today: Identity (users, auth, seeding, terms and conditions: sign-up needs the current legal documents for the role, and `TermsGateFilter` answers 428 to a Customer, Tailor or Rider who has not accepted a newly published version; `/api/auth` and `/api/legal` are never gated, Admins are exempt; account security: known devices, geo-tagged `SecurityEvent`s, emailed 6-digit codes for sign-ins from a new device or country, alerts, "this wasn't me", dormancy sweep; other modules geo-tag actions through `ISecurityEvents` and check `IAccountStatus.IsDormantAsync` before payouts), Measurement (scans and versioned measurement sets; orders reach sets only through `IMeasurementSets`), Notification (in-app, SignalR, FCM, email, device tokens), Support (tickets), Tailors (tailor profiles, photos, KYC and verification; customers only ever see Verified tailors; the catalogue of designs: a design is public only when Published, with a finished photo, and its tailor is Verified; orders read designs and update best-seller counters through `IDesignCatalogue`), Pricing (commission, rider-fee and customer service-fee rules, global with per-user overrides; tax rules per country, none seeded unless `PRICING_DEFAULT_VAT_BPS` is above zero (TailorFit launches without VAT and an admin adds a rule when it applies): customer prices are tax-inclusive and `CheckoutCalculator` extracts the tax from each line, never adds it; orders take a `CheckoutQuote` from `IPricingRules.QuoteAsync` when placed and keep it as `OrderCharges`; delivery tariffs (global, country or city, most specific wins) price each rider trip as base + road km × rate + handling + express + long-distance surcharge, plus a refundable extras buffer per delivered order that is never taxed and that admins switch on or off for new checkouts through `/api/admin/pricing/delivery-settings`; the rider earns their rider-commission share (90% by default) of each trip fee when the trip is completed; a Customer rule's `riderFeePerLegMinor` fixes that customer's fee per trip), Compliance (due diligence: next of kin, guarantors with admin investigation, the blacklist; Identity refuses blacklisted emails, phones and devices at sign-up, sign-in and refresh through `IBlacklist`; rider dispatch must check `IDueDiligence.CanRiderGoOnlineAsync`), Orders (the order state machine: `OrderTransitions` is the only table of allowed moves, each by named actors; every move appends an `OrderEvent` and notifies the other parties; customers, tailors, assigned riders and admins read the timeline, everyone else gets 404; payments, dispatch and timers move orders as System through `IOrderWorkflow`; customers place orders from orderable designs with one of their own measurement versions, choosing rider Delivery (road distance from the tailor to their map pin through `IRoutePlanner`, frozen on the order as `OrderDelivery`) or SelfPickup (no trips or buffer; the tailor moves ReadyForPickup to Delivered), and the order keeps copies of the title, price, addresses and pricing rules; tailors see measurements but no addresses, riders see addresses but no measurements), Payments (Paystack behind `IPaymentProvider`; a payment counts only when the provider's verify API confirms the reference, amount and currency, and settling is idempotent; an append-only double-entry ledger, enforced by a database trigger, where a capture debits `clearing:{provider}` with the gross amount and credits the tax to `tax:{name}:{country}` and the rest to `escrow:{orderId}`; provider fees are booked separately at settlement, never netted from a capture; payouts and refunds read escrow through `IEscrow`; `GET /api/admin/payments/reconciliation` lists every disagreement), Admin (dashboard stats).

Paged lists take `page` and `pageSize` through `PageRequest` (size 1 to 50) and return `PagedResponse<T>` (BuildingBlocks/Application/Paging.cs).

Adding a feature: put it in the owning module; add a use-case class in `Application/`, a repository method or client behind an interface, register both in `<Name>Module.cs`, and keep the controller to request/response mapping. Another module is reached only through its `Contracts/`.

## Integration tests
`Tests/Integration/` runs the real API (all modules, JWT auth, EF Core migrations) against a real PostgreSQL 17 container started by Testcontainers. **Docker must be running** for `dotnet test`; GitHub's Ubuntu runners have it.
- `TailorFitApiFactory` hosts the API. Cloudflare R2 is replaced by `InMemoryObjectStorage`, Paystack by `FakePaystack` (sign webhooks with `FakePaystack.Sign`, set what verify reports with `Complete`) and Google Routes by `FakeGoogleRoutes` (every route is 12 km unless `SetRoute` or `NoRouteTo` says otherwise for a destination; use unique coordinates and cities per test); Firebase, Resend and Modal stay unconfigured.
- `await api.CreateClientAsync(TestRoles.Customer)` gives a client signed in as a brand-new user of that role (`Admin` signs in as the bootstrap admin). Registering by hand? Pass `await api.TermsForAsync(role)` as `AcceptedTerms`. `api.CreateAnonymousClient()` has no token.
- Tests don't reset tables between runs; each test creates its own users, so data never overlaps.
- Mark a test class `[Collection(IntegrationCollection.Name)]` and take `TailorFitApiFactory` in its constructor.
- **New endpoint?** Add a row to `RoleMatrixTests.Endpoints` with the roles allowed. The matrix checks 401 for anonymous, 403 for other roles, and that allowed roles get through.
