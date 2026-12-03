# TailorFit --- Microservices Architecture and Engineering Standard

**Status:** Proposed engineering standard\
**Purpose:** Define service boundaries and rules for services that are
independently deployed\
**Important:** This document does not require every module to become a
microservice immediately.

## 1. Architecture strategy

Use a modular ASP.NET Core backend first, with explicit bounded contexts
and contracts. Extract a bounded context into a separately deployed
service only when there is a concrete reason such as independent
scaling, release cadence, security boundary, technology requirement,
reliability isolation, or team ownership.

A microservice must own a business capability and its data. It must not
be a thin HTTP wrapper around another service's database.

## 2. Candidate service boundaries

Potential future services:

  -----------------------------------------------------------------------
  Service                 Primary ownership       Likely implementation
  ----------------------- ----------------------- -----------------------
  Identity Service        Accounts,               ASP.NET Core or
                          authentication          identity provider
                          integration, roles and  
                          permissions             

  Customer & Tailor       Customer and tailor     ASP.NET Core
  Service                 profiles                

  Measurement Service     Measurement records,    ASP.NET Core
                          versions and consent    
                          metadata                

  Catalog & Design        Styles, fabrics, design ASP.NET Core
  Service                 briefs and              
                          customization           

  Order Service           Quotations, orders and  ASP.NET Core
                          order lifecycle         

  Payment Service         Payment intents,        ASP.NET Core
                          provider integrations,  
                          refunds and             
                          reconciliation          

  Production & Delivery   Production stages and   ASP.NET Core
  Service                 delivery workflow       

  Notification Service    Email, SMS, push and    ASP.NET Core
                          in-app delivery         

  AI Processing Service   Image analysis, AI      Python
                          recommendations,        
                          body-pose assistance    
                          and 3D processing       

  Support & Operations    Cases, incidents,       ASP.NET Core
  Service                 assignments, SLAs and   
                          support workflow        

  Reporting Service       Read models,            ASP.NET Core or
                          dashboards, exports and dedicated analytics
                          scheduled reports       stack
  -----------------------------------------------------------------------

These are candidate boundaries, not a mandate to create eleven
deployments on day one. Combine closely related modules until
independent operation is justified.

## 3. Service ownership rules

Each independently deployed service must have:

-   A clear bounded context and accountable owner.
-   Its own API and event contracts.
-   Ownership of its data and migrations.
-   Explicit authorization and service identity.
-   Independent health checks, deployment, configuration, and rollback.
-   Logs, metrics, traces, dashboards, and alerts.
-   Unit, integration, and contract tests.
-   Documented failure modes, dependencies, and recovery procedures.

No service may read or write another service's private database tables.
Cross-service data access must use APIs, published events, or approved
read projections.

## 4. Communication patterns

### Synchronous communication

Use HTTP/REST for operations requiring an immediate response and where
the caller can tolerate dependency latency. Define timeouts,
cancellation, authentication, rate limits, and consistent error
contracts.

Use synchronous calls sparingly in long chains. A request that calls
five downstream services can fail when any dependency is unavailable.

### Asynchronous communication

Use a durable message broker for long-running work, notifications,
integration events, and workflows that should continue despite temporary
service unavailability.

Possible brokers include RabbitMQ or a managed cloud messaging service.
Select one based on hosting, delivery guarantees, operational skill, and
throughput requirements; do not run multiple brokers without a clear
need.

### Event rules

-   Distinguish domain events (inside a service boundary) from
    integration events (published across boundaries).
-   Use past-tense event names, such as `OrderPlaced`,
    `PaymentConfirmed`, `ProductionStageUpdated`, and
    `SupportCaseResolved`.
-   Version event schemas deliberately.
-   Include event ID, event type, schema version, occurred-at timestamp,
    producer, and correlation/causation IDs.
-   Do not include secrets, payment credentials, full personal records,
    or body images in events.
-   Publish through a transactional outbox.
-   Consumers must be idempotent and tolerate duplicate or out-of-order
    delivery.
-   Use an inbox/deduplication record where needed.
-   Define dead-letter queues and an authorized replay procedure.

## 5. Workflow coordination and consistency

A distributed workflow is not one database transaction. Use a process
manager/saga for multi-service processes such as order payment and
production initiation.

Example order workflow:

1.  Order Service creates a pending order.
2.  Payment Service creates/authorizes a payment intent.
3.  Payment Service publishes a verified payment outcome.
4.  Order Service confirms the order and publishes `OrderConfirmed`.
5.  Production Service creates its work item.
6.  Notification Service informs the relevant customer and tailor.

Define compensating actions for failure. For example, a failed or
expired payment authorization may cause an order to expire or require
review. Refunds must be explicit, idempotent, and reconciled; do not
assume a distributed rollback can undo an external payment.

## 6. API gateway and edge security

A gateway or ASP.NET Core API host may provide a consistent public entry
point, routing, rate limiting, and cross-cutting policies. It must not
become the location for domain business logic.

-   Public clients must not call private worker or internal service
    endpoints directly.
-   Authenticate users at the edge and authorize each service operation.
-   Services must validate trusted identity/claims rather than blindly
    trusting arbitrary headers.
-   Use TLS between services where appropriate.
-   Use workload identity or managed secrets for service authentication.
-   Apply rate limits, request-size limits, and upload controls.
-   Do not expose internal service discovery or broker endpoints
    publicly.

## 7. Resilience requirements

-   Set explicit connection and request timeouts.
-   Propagate cancellation.
-   Retry only transient failures and only when safe.
-   Use exponential backoff with jitter and bounded attempts.
-   Use circuit breakers or bulkheads where they improve fault
    isolation.
-   Apply idempotency to commands that can create side effects.
-   Use fallbacks only when their semantics are safe; never fabricate
    payment success or measurement results.
-   Provide graceful degradation for non-critical services such as
    recommendations.
-   Define queue limits, backpressure, and overload behavior.

## 8. Data and reporting

Each service owns its write model. Cross-service reports should use
event-fed read projections or a reporting service, not direct joins
across private production databases.

A reporting projection must identify source events, freshness,
reconciliation approach, and handling for corrections or late events.
Financial reporting must be reconciled to authoritative payment records.

## 9. Support and incident operations

The Support & Operations capability must be able to link cases to
service names, environment, release version, correlation ID, event/job
ID, and sanitized diagnostic references.

Support agents must not receive unrestricted access to service
databases, production secrets, or raw sensitive logs. Provide controlled
case views, redacted diagnostics, audited actions, and escalation to
engineering.

Production incidents should have severity, impact, start/end times,
owner, mitigation, root cause, corrective actions, and post-incident
review. Keep customer support cases distinct from internal engineering
incidents, while allowing a controlled relationship between them.

## 10. Observability standard

Use consistent correlation and trace propagation across HTTP, broker
messages, workers, and scheduled jobs.

Minimum signals:

-   Structured logs.
-   Distributed traces.
-   Request rate, latency, and error rate.
-   Queue depth, oldest message age, retries, and dead-letter count.
-   Worker duration and failure rate.
-   Dependency health.
-   Business metrics such as order progression and payment outcome, with
    privacy-safe labels.

Define service dashboards, alert ownership, severity, runbooks, and
on-call/escalation procedures.

## 11. Deployment and configuration

-   Package services as reproducible containers where appropriate.
-   Use separate development, test/staging, and production environments.
-   Externalize configuration and secrets.
-   Use health checks, rolling/canary deployment where supported, and
    rollback plans.
-   Apply database migrations through controlled deployment steps.
-   Maintain backward-compatible APIs and event schemas during rolling
    upgrades.
-   Use infrastructure as code where practical.
-   Restrict network access and service permissions by environment.

## 12. Microservice extraction checklist

Before extracting a module, answer:

1.  Is the business boundary stable?
2.  Is independent deployment or scaling genuinely needed?
3.  Does the service have a clear data owner?
4.  Are API and event contracts defined?
5.  Can the service operate if a dependency is temporarily unavailable?
6.  Are idempotency, retries, and failure recovery designed?
7.  Are logs, traces, metrics, alerts, and runbooks ready?
8.  Can the team deploy, secure, support, and restore it?
9.  Is the operational cost justified?

If not, keep it as a module in the ASP.NET Core application.

## 13. AI assistant rules

Do not create a microservice solely to satisfy a folder diagram. Do not
share EF entities or database tables across services. Do not assume
exactly-once message delivery. Do not publish an event before the owning
database transaction commits. Do not add synchronous dependency chains
without timeouts and failure handling.

For each new service, produce its responsibility statement, data
ownership, API/event contracts, threat considerations, deployment
configuration, observability plan, and tests before implementation.

## 14. Definition of done

A service is production-ready only when its ownership and contracts are
documented, its data is isolated, authorization is enforced, message
processing is idempotent, failures are recoverable, telemetry and alerts
exist, deployment/rollback are tested, and support runbooks are
available.
