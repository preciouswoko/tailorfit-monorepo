# TailorFit --- End-to-End System Architecture

**Status:** Proposed target architecture\
**Purpose:** Explain how the Flutter applications, ASP.NET Core
platform, Python AI capabilities, microservices, data stores, and
in-house support system work together.

## 1. Product and system boundary

TailorFit is a custom-fashion and tailoring platform. Its application
experiences may include customers, tailors, support agents, supervisors,
operations staff, and administrators.

The platform should support the journey:

**Discover → Select Design → Measurements → Request Quote → Order →
Payment → Production → Delivery → Support → Repeat**

The system must maintain a reliable business record of each stage. AI
output and generated visual assets assist the process; they do not
independently authorize orders, payments, or production decisions.

## 2. High-level architecture

``` mermaid
flowchart TB
    subgraph Clients["Client Applications"]
        Customer["Flutter Customer App"]
        Tailor["Flutter Tailor App"]
        Admin["Web Admin / Operations Portal"]
        SupportUI["In-house Support Portal"]
    end

    Gateway["Public API / ASP.NET Core API Host"]

    subgraph Core["ASP.NET Core Business Platform"]
        Identity["Identity & Access"]
        Profiles["Customer & Tailor"]
        Measure["Measurements & Consent"]
        Catalog["Catalog & Design"]
        Orders["Quotation & Order"]
        Payments["Payments & Reconciliation"]
        Production["Production & Delivery"]
        Support["Support & Incident Management"]
        Reporting["Reporting & Read Models"]
        Notify["Notification Orchestration"]
    end

    subgraph Async["Asynchronous Infrastructure"]
        Broker["Message Broker"]
        Workers["Background Workers"]
    end

    subgraph AI["Python AI Platform"]
        AIAPI["FastAPI Internal API"]
        AIWorkers["AI / CV / 3D Workers"]
        Models["Model Runtime / Model Registry"]
    end

    subgraph Data["Data and Asset Stores"]
        DB[("PostgreSQL")]
        Redis[("Redis - optional")]
        ObjectStore[("Object Storage: photos, documents, GLB")]
        Analytics[("Reporting Read Store - when needed")]
    end

    Customer --> Gateway
    Tailor --> Gateway
    Admin --> Gateway
    SupportUI --> Gateway
    Gateway --> Core

    Core <--> DB
    Core <--> Redis
    Core <--> ObjectStore
    Core --> Broker
    Broker --> Workers
    Workers --> Notify
    Workers --> AIAPI
    AIAPI --> AIWorkers
    AIWorkers --> Models
    AIWorkers <--> ObjectStore
    AIAPI --> Broker
    Broker --> Reporting
    Reporting --> Analytics
```

The diagram shows logical capabilities. In the initial release, many
ASP.NET Core modules can be deployed together. Extract services only
when justified.

## 3. Technology responsibility matrix

  -----------------------------------------------------------------------
  Concern                 Primary technology      Authority
  ----------------------- ----------------------- -----------------------
  Mobile customer and     Flutter/Dart            UI state only
  tailor UX                                       

  Admin and support UI    Web application         UI state only
                          (technology selected    
                          separately)             

  Authentication and      ASP.NET Core / chosen   Identity authority
  authorization           identity provider       

  Customer and tailor     ASP.NET Core            Business system of
  records                                         record

  Measurements and        ASP.NET Core            Business record; AI may
  consent                                         estimate

  Catalog, design         ASP.NET Core            Business system of
  requests and quotations                         record

  Orders and production   ASP.NET Core            Business system of
  workflow                                        record

  Payment state and       ASP.NET Core + payment  Verified backend record
  reconciliation          providers               

  AI and computer vision  Python                  Processing result, not
                                                  business authority

  3D model                Python or specialist    Asset output and
  generation/processing   service/tool            provenance

  Notifications           ASP.NET Core            Delivery status
                          orchestration and       
                          providers               

  Support cases and       ASP.NET Core Support    Support system of
  incidents               module                  record

  Operational reporting   ASP.NET Core read       Authorized reporting
                          models/reporting        views

  Photos, documents and   Object storage          Binary asset storage
  3D files                                        
  -----------------------------------------------------------------------

## 4. End-to-end request patterns

### 4.1 Normal interactive API request

1.  Flutter calls a public, versioned ASP.NET Core API over HTTPS.
2.  ASP.NET Core authenticates the user and authorizes access to the
    requested resource.
3.  The owning module validates the command and executes its business
    rules.
4.  PostgreSQL commits the transaction.
5.  ASP.NET Core returns a stable response DTO.
6.  Flutter updates its presentation state.

Flutter must not connect directly to PostgreSQL, Redis, the broker, or
private Python workers.

### 4.2 Long-running AI or 3D job

1.  Flutter uploads an image through an authorized ASP.NET Core upload
    flow or obtains a narrowly scoped upload URL.
2.  ASP.NET Core checks file limits, ownership, consent, and permitted
    use; the asset is stored in private object storage.
3.  The Design or Measurement module creates a processing request and a
    durable job/outbox record.
4.  A worker dispatches an authenticated request or message to Python.
5.  Python validates the job and processes it asynchronously.
6.  Python stores output assets in object storage and emits a result
    event or calls a secured callback.
7.  ASP.NET Core validates the result, records its provenance and
    status, and exposes an authorized result endpoint.
8.  Flutter polls the ASP.NET Core job-status endpoint or receives an
    app notification, then retrieves the authorized preview/model.
9.  The customer reviews AI-estimated measurements or design output. A
    user/tailor confirmation step is required before production use
    where appropriate.

Python should not update ASP.NET Core business tables directly.

### 4.3 Payment and order flow

1.  Flutter requests an order/quotation action from ASP.NET Core.
2.  Order logic validates pricing, tailor availability, customer
    ownership, and order state.
3.  Payment module creates a payment intent with the selected provider.
4.  Provider confirmation is verified server-to-server using
    provider-specific signature/authentication and reconciliation rules.
5.  Payment module records the verified outcome idempotently.
6.  An outbox event is published.
7.  Order/Production modules react to the event according to the defined
    workflow.
8.  Notification module sends status updates.
9.  Support can view authorized payment references and statuses but
    cannot manually mark a payment successful without a controlled,
    audited reconciliation process.

### 4.4 Support and issue resolution flow

1.  A customer, tailor, or internal staff member creates a case through
    an authorized interface.
2.  ASP.NET Core Support validates the requester, case category, linked
    customer/order/payment references, and attachment permissions.
3.  The case receives a unique reference, priority, status, queue, and
    SLA policy.
4.  A support agent reviews the case, communicates with the requester,
    adds private notes, and assigns or escalates it.
5.  If technical investigation is needed, the agent creates or links an
    engineering incident using sanitized diagnostic details, correlation
    ID, app version, environment, and affected service.
6.  Engineering resolves the incident and records root cause,
    mitigation, corrective action, and release reference.
7.  Support communicates the outcome and records a resolution code.
8.  The case is resolved and later closed according to policy; it can be
    reopened with a reason.
9.  Reporting projections update backlog, SLA, escalation, incident, and
    resolution dashboards.

Support users access approved APIs and read models only. They do not
query production databases directly or receive unrestricted access to
logs and secrets.

## 5. In-house Support and Operations system

Treat the support portal as an internal product surface with its own
navigation and permissions.

### Roles

-   Support Agent: view and manage assigned/queued cases within
    permission.
-   Support Supervisor: assign work, manage escalations, approve
    selected actions, and monitor team performance.
-   Support Administrator: configure categories, queues, priorities, SLA
    policies, and templates.
-   Operations Agent: handle defined operational workflows.
-   Engineering/Incident Responder: access linked technical incidents
    and approved diagnostics.
-   Auditor/Read-only: access authorized audit and reporting views.
-   Platform Administrator: manage platform configuration, not
    automatically entitled to view all customer-sensitive content.

### Core support records

-   SupportCase: case identity, requester, category, priority, status,
    ownership, SLA, linked business references.
-   CaseMessage: customer-visible conversation entries.
-   InternalNote: staff-only notes with strict authorization.
-   CaseAttachment: private object reference, metadata, scan state, and
    access policy.
-   CaseAssignment: queue, team, agent, and assignment history.
-   CaseActivity: append-only audit/timeline entries.
-   Resolution: resolution code, description, actor, and timestamp.
-   ServiceIncident: affected service, environment, version, severity,
    impact, correlation references, mitigation, root cause, and
    corrective actions.
-   SLAPolicy: response/resolution targets, business hours, pause
    conditions, and escalation rules.

Keep customer support cases distinct from engineering incidents. A case
can be linked to an incident; one incident can affect many customer
cases.

### Support dashboards and reports

-   New, open, waiting, resolved, and closed cases.
-   Backlog age and overdue cases.
-   First response and resolution SLA.
-   Case volume by type, channel, category, tailor, order stage, and
    date.
-   Escalation and reassignment trends.
-   Reopen and repeat-contact rates.
-   Payment and delivery enquiries.
-   Technical incidents by service, version, severity, and time to
    recovery.
-   Agent/team workload and resolution outcomes.
-   Exportable reports with permission checks and audit records.

Define each metric precisely. Display time zone and data freshness.
Avoid exposing sensitive customer data in broad management reports.

## 6. Data stores and ownership

### PostgreSQL

Primary transactional system for ASP.NET Core-owned business data. Keep
module ownership explicit. A modular monolith may share one physical
database initially, but modules must not bypass each other's application
boundaries or write to each other's tables.

### Object storage

Store customer reference photos, tailor portfolio images, attachments,
generated previews, and GLB/glTF files in private object storage.
PostgreSQL stores metadata and references. Use short-lived access URLs
or an authenticated asset-delivery endpoint.

### Redis

Optional cache, rate-limit store, short-lived coordination, or
distributed state. It is not the source of truth for orders, payments,
or support cases.

### Reporting read store

Introduce a separate reporting database/projection only when query
volume or analytical needs justify it. Build it from controlled events
or scheduled extracts and document freshness and reconciliation.

## 7. Event examples and ownership

  -----------------------------------------------------------------------------
  Event                         Producer                Consumers (examples)
  ----------------------------- ----------------------- -----------------------
  `CustomerRegistered`          Identity/Customer       Notification, Reporting

  `MeasurementProfileUpdated`   Measurement             Design, Reporting

  `DesignProcessingRequested`   Design/Measurement      AI dispatcher

  `DesignAssetGenerated`        AI integration adapter  Design, Notification

  `QuotationSubmitted`          Order                   Notification, Reporting

  `OrderConfirmed`              Order                   Production,
                                                        Notification, Reporting

  `PaymentConfirmed`            Payment                 Order, Notification,
                                                        Reporting

  `ProductionStageUpdated`      Production              Order read model,
                                                        Notification, Reporting

  `DeliveryCompleted`           Delivery                Order, Notification,
                                                        Reporting

  `SupportCaseCreated`          Support                 Notification, Reporting

  `SupportCaseEscalated`        Support                 Supervisor
                                                        notification, Reporting

  `ServiceIncidentResolved`     Support/Incident        Linked cases, Reporting
  -----------------------------------------------------------------------------

Events are integration contracts, not direct instructions to modify
another service's database. Define schemas, versioning, idempotency, and
privacy rules before publishing.

## 8. Security boundaries

-   Flutter receives only public APIs and user-scoped asset access.
-   ASP.NET Core is the policy enforcement point for business
    authorization.
-   Python is private/internal by default and accepts only authenticated
    service requests.
-   Broker and database endpoints are private.
-   Service-to-service credentials are stored in managed
    secrets/configuration.
-   Support permissions are separate from customer/tailor roles.
-   Internal notes and customer-visible messages are different data
    types or have enforceable visibility controls.
-   Body photos and measurements require purpose limitation, consent,
    access logging, and retention/deletion rules.
-   Payment provider secrets and verification logic remain server-side.
-   All privileged support, payment, export, and access actions are
    audited.

## 9. Deployment topology

A sensible first production topology:

``` text
Internet
   |
TLS / WAF / Reverse Proxy
   |
ASP.NET Core API
   |---- PostgreSQL
   |---- Object Storage
   |---- Redis (optional)
   |---- Message Broker (if asynchronous workloads require it)
   |
ASP.NET Core Worker
   |---- Message Broker
   |---- Notification Providers
   |---- Python Private API / Queue
   |
Python API + AI Workers
   |---- Model Runtime
   |---- Object Storage
   |---- Message Broker
```

Deploy the support portal UI separately or as a protected web
application, but use the same authorized ASP.NET Core support APIs. Keep
development, staging, and production isolated.

## 10. Reliability and recovery

-   Use database transactions and outbox for state changes that publish
    events.
-   Assume messages can be delivered more than once.
-   Make handlers and job submissions idempotent.
-   Use bounded retries and dead-letter queues.
-   Define recovery procedures for stuck AI jobs, failed notifications,
    payment uncertainty, and delayed event consumers.
-   Reconcile payment-provider records rather than assuming a webhook is
    the only source of truth.
-   Back up databases and object metadata; test restoration.
-   Monitor queue age, worker health, API latency, error rates, payment
    exceptions, and support SLA breaches.

## 11. Delivery roadmap

### Stage 1 --- Foundation

Flutter app foundation, ASP.NET Core modular backend, identity,
profiles, PostgreSQL, storage, logging, CI/CD, and API contracts.

### Stage 2 --- Core tailoring marketplace

Tailor discovery, catalog, measurement records, design requests,
quotations, orders, and production stages.

### Stage 3 --- Payments and support operations

Payment-provider integration, reconciliation, delivery, support cases,
agent portal, assignments, SLAs, audit history, and operational reports.

### Stage 4 --- Python AI capabilities

Private FastAPI service, consent-aware image processing, AI job
orchestration, model evaluation, and measurement assistance.

### Stage 5 --- 3D experience

Prepared GLB/glTF viewer, asset pipeline, performance validation, and
then evaluation of advanced garment simulation or AI 3D generation.

### Stage 6 --- Selective microservice extraction

Extract only proven boundaries with independent scaling, deployment, or
ownership needs. Add broker-driven contracts, projections, service
dashboards, and operational runbooks.

## 12. Architecture decisions that must be recorded

Before implementation, record decisions for:

-   Identity provider and role/permission model.
-   Admin/support frontend technology.
-   Hosting/cloud provider and regions.
-   PostgreSQL deployment and backup strategy.
-   Object storage and private asset delivery.
-   Message broker choice and delivery semantics.
-   Payment providers and reconciliation rules.
-   Support case categories, severity, SLA calendar, and escalation
    policy.
-   AI model/provider, license, quality criteria, and data-retention
    terms.
-   3D model formats, viewer package, and garment simulation
    requirements.
-   Data protection, consent, retention, export, and deletion policies.

Do not silently assume these decisions have been made.

## 13. End-to-end definition of done

A feature is complete only when its Flutter experience, ASP.NET Core
business rules, Python integration if needed, data ownership, API/event
contracts, authorization, audit requirements, error states, tests,
observability, support workflow, and deployment implications have been
considered and verified.
