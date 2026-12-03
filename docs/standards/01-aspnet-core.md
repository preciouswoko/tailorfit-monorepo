# TailorFit --- ASP.NET Core Architecture Standard

**Status:** Proposed engineering standard\
**Primary responsibility:** System of record for TailorFit business
operations\
**Applies to:** ASP.NET Core APIs, background workers, internal support
and operations modules

## 1. Purpose and architectural position

ASP.NET Core is the authoritative business backend for TailorFit. It
owns business rules, authorization, transactional workflows, customer
and tailor records, measurements, design requests, orders, quotations,
payments, delivery coordination, support cases, and operational
reporting.

Use **Modular Monolith / Clean Architecture as the initial
implementation style** unless a service has a demonstrated need to be
independently deployed, scaled, secured, or owned. A modular monolith is
not a reason to mix domains: enforce module boundaries from the
beginning so modules can be extracted later.

Do not create a distributed system simply to label the product
microservices. Distributed transactions, deployment, observability, and
operational support add real cost.

## 2. Core technology baseline

-   ASP.NET Core Web API on a supported .NET LTS release selected for
    the repository.
-   C# with nullable reference types enabled.
-   Entity Framework Core for relational persistence where appropriate.
-   PostgreSQL as the recommended primary relational database.
-   Redis only for justified caching, distributed coordination, or
    short-lived state.
-   OpenAPI for API contracts.
-   Background workers for asynchronous and scheduled work.
-   Object storage for photos, documents, generated previews, and
    GLB/glTF assets.
-   Structured logging, distributed tracing, metrics, and health checks.
-   Automated unit, integration, and contract tests.

Select exact package versions centrally and verify compatibility before
adding dependencies. Do not upgrade frameworks or packages casually.

## 3. Solution and folder structure

Use a solution organized by bounded context. The following is a target
structure; adapt to the existing repository without duplicating projects
or layers.

``` text
TailorFit.Backend/
├── TailorFit.sln
├── Directory.Build.props
├── Directory.Packages.props
├── src/
│   ├── BuildingBlocks/
│   │   ├── BuildingBlocks.Domain/
│   │   ├── BuildingBlocks.Application/
│   │   ├── BuildingBlocks.Infrastructure/
│   │   └── BuildingBlocks.Contracts/
│   ├── Host/
│   │   ├── TailorFit.Api/
│   │   └── TailorFit.Worker/
│   └── Modules/
│       ├── Identity/
│       │   ├── TailorFit.Identity.Domain/
│       │   ├── TailorFit.Identity.Application/
│       │   ├── TailorFit.Identity.Infrastructure/
│       │   └── TailorFit.Identity.Contracts/
│       ├── Customer/
│       ├── Tailor/
│       ├── Measurement/
│       ├── Catalog/
│       ├── Design/
│       ├── Order/
│       ├── Payment/
│       ├── Production/
│       ├── Delivery/
│       ├── Notification/
│       ├── Support/
│       └── Reporting/
├── tests/
│   ├── UnitTests/
│   ├── IntegrationTests/
│   ├── ArchitectureTests/
│   └── ContractTests/
├── deploy/
│   ├── docker/
│   └── infrastructure/
└── docs/
```

Each module should contain only the layers it actually needs. Do not
create empty projects or ceremonial abstractions.

## 4. Module responsibilities

  -----------------------------------------------------------------------
  Module                              Responsibility
  ----------------------------------- -----------------------------------
  Identity                            Authentication integration,
                                      accounts, roles, permissions,
                                      sessions

  Customer                            Customer profile and preferences

  Tailor                              Tailor profile, shop details,
                                      service area, availability and
                                      verification

  Measurement                         Measurement profiles, versions,
                                      units, consent and measurement
                                      history

  Catalog                             Garment categories, styles,
                                      fabrics, options and catalog
                                      metadata

  Design                              Design briefs, reference images,
                                      customization selections and
                                      generated assets

  Order                               Order lifecycle, quotation
                                      acceptance, cancellations and order
                                      history

  Payment                             Payment intents, provider
                                      references, verified payment
                                      status, refunds and reconciliation

  Production                          Tailor acceptance, work stages,
                                      progress updates and completion
                                      evidence

  Delivery                            Pickup, dispatch, tracking and
                                      delivery confirmation

  Notification                        Email, push, SMS and in-app
                                      notification orchestration

  Support                             Customer cases, complaints,
                                      disputes, technical incidents,
                                      assignments, SLAs and resolution

  Reporting                           Operational and management read
                                      models, exports and scheduled
                                      reports
  -----------------------------------------------------------------------

A module owns its domain rules and persistence model. Other modules must
use its public application interfaces or published integration contracts
rather than accessing its internal repositories or tables.

## 5. Clean Architecture rules

Within a module, use these responsibilities:

``` text
Module/
├── Domain/
│   ├── Entities/
│   ├── ValueObjects/
│   ├── Enums/
│   ├── Events/
│   ├── Exceptions/
│   └── Rules/
├── Application/
│   ├── Abstractions/
│   ├── Features/
│   │   └── <UseCase>/
│   │       ├── CommandOrQuery.cs
│   │       ├── Handler.cs
│   │       └── Validator.cs
│   ├── DTOs/
│   └── Behaviors/
├── Infrastructure/
│   ├── Persistence/
│   ├── Repositories/
│   ├── ExternalServices/
│   └── DependencyInjection.cs
└── Contracts/
    ├── Requests/
    ├── Responses/
    └── Events/
```

Rules:

-   Domain contains business invariants and must not depend on ASP.NET
    Core, EF Core, or UI frameworks.
-   Application coordinates use cases and depends on domain
    abstractions.
-   Infrastructure implements persistence and external integrations.
-   API is an adapter: authenticate, validate transport input, invoke
    application behavior, and map the response.
-   Avoid business logic in controllers, middleware, EF entities, and
    background-job classes.
-   Use dependency inversion; do not allow circular module references.
-   Use domain events for meaningful domain facts, not as a replacement
    for ordinary method calls.

## 6. API standards

-   Use versioned, documented HTTP APIs.
-   Use resource-oriented routes and consistent HTTP status codes.
-   Define request and response DTOs; do not expose EF entities.
-   Validate inputs at the API/application boundary.
-   Return a consistent error format, preferably Problem Details with
    stable application error codes.
-   Use pagination, filtering, sorting, and limits for collection
    endpoints.
-   Support idempotency for operations that can create financial or
    other consequential side effects.
-   Never trust client-supplied payment success, role, price,
    measurement ownership, or order state.
-   Generate and publish OpenAPI specifications; treat breaking changes
    deliberately.
-   Use correlation IDs across API, worker, and downstream service
    calls.

## 7. Data ownership and persistence

-   PostgreSQL is the default transactional database.
-   Define module ownership for every table and migration.
-   Modules must not write directly into another module's tables.
-   Use explicit transactions for changes within one database boundary.
-   For cross-module workflows, use domain events, integration events,
    and process managers/sagas where appropriate.
-   Use the transactional outbox when a database change must reliably
    publish an event.
-   Use inbox/deduplication handling for at-least-once message delivery.
-   Store binary assets in object storage; store metadata, ownership,
    checksums, and storage references in PostgreSQL.
-   Do not store large image or GLB binary payloads in ordinary
    relational rows without a specific reason.
-   Define retention, backup, restore, and deletion policies, including
    personal data.

## 8. Security and authorization

-   Use a trusted identity provider or a deliberately designed identity
    module.
-   Apply role-based and, where needed, resource/claim-based
    authorization.
-   Enforce tenant, user, customer, tailor, and support-agent data
    boundaries server-side.
-   Apply least privilege to service identities and database
    credentials.
-   Store secrets in a managed secret store or protected deployment
    configuration.
-   Require HTTPS; protect cookies/tokens and validate issuer, audience,
    expiry, and signing keys.
-   Audit privileged actions, payment actions, measurement access,
    support case access, and data exports.
-   Mask sensitive personal information in logs and support screens.
-   Define explicit consent and access controls for body photos and
    measurements.
-   Rate-limit sensitive endpoints and protect file uploads with type,
    size, malware, and access checks.

## 9. In-house Support and Operations module

Support is a first-class business capability. It is not a shared mailbox
and must not be implemented as unrestricted database access.

### 9.1 Case types

Support should handle at least:

-   Customer complaint or service request.
-   Tailor complaint or dispute.
-   Order, quotation, production, or delivery issue.
-   Payment, refund, or reconciliation enquiry.
-   Account, identity, or access issue.
-   Technical incident or bug report.
-   Internal operational request.
-   Safety, abuse, fraud, or policy escalation.

### 9.2 Case lifecycle

Use a configurable lifecycle, for example:

``` text
New → Triaged → Assigned → In Progress
                         ↓
                  Waiting for Customer
                         ↓
                  Waiting for Internal Team
                         ↓
                 Resolved → Closed
                         ↓
                      Reopened
```

Do not treat `Resolved` and `Closed` as interchangeable. Resolution
records the proposed fix/outcome; closure records that the case is
accepted as complete under policy.

### 9.3 Support capabilities

-   Unique case/ticket number and case type.
-   Priority, severity, status, category, source, and tags.
-   Link to customer, tailor, order, payment reference, delivery, or
    incident where authorized.
-   Assignment to agent, team, queue, and supervisor.
-   Internal notes separated from customer-visible replies.
-   Attachments with secure access and malware scanning.
-   Conversation timeline and immutable activity/audit history.
-   SLA policies for first response and resolution, including business
    hours and pause rules.
-   Escalation rules and overdue alerts.
-   Reopen reason and resolution code.
-   Customer satisfaction feedback where appropriate.
-   Saved views, search, filters, exports, and dashboards.
-   Role-based access for agent, supervisor, support administrator,
    auditor, and read-only operations roles.

### 9.4 Technical incident and bug resolution

Create an incident/issue workflow linked to support cases. Capture
environment, app version, device/platform, correlation ID, timestamp,
affected service, sanitized error details, severity, impact,
reproduction steps, owner, workaround, root cause, corrective action,
release/version, and post-incident review.

Never expose stack traces, secrets, internal infrastructure details, or
other customers' information to ordinary customers.

### 9.5 Support reporting

Provide controlled reports for:

-   Ticket volume by type, channel, category, and period.
-   Open backlog and aging.
-   First-response and resolution SLA attainment.
-   Reopened and repeat cases.
-   Escalations and overdue cases.
-   Complaints by tailor, order stage, or service area.
-   Payment-related enquiries and refund status (read from authorized
    payment views).
-   Incident frequency, affected versions, and time to recovery.
-   Agent/team workload and outcomes.
-   Resolution codes and customer feedback.

Reports must define their metrics, time zone, filters, permissions, and
data freshness. Export actions must be audited. Support users must not
be able to alter financial records to resolve a ticket.

## 10. Reporting architecture

Use query/read models for dashboards and reports. Do not make reporting
queries degrade critical order or payment transactions.

-   Start with optimized read-only queries and indexed views/projections
    where sufficient.
-   For heavier reporting, maintain reporting projections updated
    through integration events.
-   Label reports with their as-of time and data freshness.
-   Apply the same authorization and personal-data controls to exports
    as to screens.
-   Financial reports must reconcile to authoritative payment/ledger
    records, not merely UI status fields.

## 11. Background processing and integrations

Use background workers for notifications, image-processing
orchestration, scheduled reports, SLA timers, reconciliation, and
retryable tasks.

-   Use a durable queue for important asynchronous work.
-   Make handlers idempotent.
-   Use bounded retries with backoff and dead-letter handling.
-   Distinguish transient from permanent errors.
-   Do not retry non-idempotent payment actions blindly.
-   Record job state and correlation IDs.
-   Provide safe replay procedures with authorization and audit.

## 12. Observability and operational readiness

Every API and worker should provide:

-   Structured logs with correlation and trace identifiers.
-   Metrics for request latency, errors, queue depth, job failures, and
    dependency health.
-   Distributed tracing across HTTP and messaging boundaries.
-   Liveness and readiness health checks.
-   Alerting for service degradation, queue buildup,
    payment/reconciliation failures, and SLA breaches.
-   Redaction of credentials, tokens, body measurements, and personal
    information.

## 13. Testing requirements

-   Domain unit tests for invariants and state transitions.
-   Application tests for use cases and authorization-sensitive
    behavior.
-   Infrastructure integration tests using isolated test dependencies.
-   API integration tests for contracts and error responses.
-   Contract tests for service and event schemas.
-   Architecture tests to prevent forbidden project references.
-   End-to-end tests for sign-up, tailor onboarding, measurement,
    quotation, order, payment, production, delivery, and support
    resolution.
-   Tests for duplicate messages, retries, timeout, and partial failure.

## 14. AI coding assistant workflow

Before coding:

1.  Inspect the solution, existing modules, package versions, and
    conventions.
2.  Identify the owning module and its public contract.
3.  Confirm the business rule and API/event schema; do not guess.
4.  Propose the files and tests to change.

While coding:

1.  Keep changes within the owning module.
2.  Preserve layer and dependency boundaries.
3.  Do not bypass application services or authorization.
4.  Add validation, audit, idempotency, and tests where the use case
    requires them.
5.  Do not introduce a new microservice or package without explaining
    the operational benefit.

After coding:

1.  Run `dotnet format`.
2.  Run `dotnet build`.
3.  Run relevant tests with `dotnet test`.
4.  Report commands actually run and their results.
5.  Identify migrations, configuration, deployment, and operational
    changes.

## 15. Definition of done

A change is complete only when the business behavior is implemented,
authorization and validation are enforced, data ownership is respected,
relevant tests pass, logs are safe, API/event contracts are documented,
and deployment/configuration implications are reported.
