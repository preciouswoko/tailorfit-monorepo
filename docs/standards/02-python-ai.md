# TailorFit --- Python AI and Processing Architecture Standard

**Status:** Proposed engineering standard\
**Primary responsibility:** Specialized AI, computer vision, image
processing, and 3D-related workloads\
**Default API framework:** FastAPI

## 1. Purpose and boundaries

Python is a specialized capability service for TailorFit. It does not
replace the ASP.NET Core business backend.

Python may perform body-pose analysis, image preprocessing, measurement
assistance, fashion recommendations, image classification, design-image
processing, and 3D asset generation or conversion where a suitable
model/tool exists.

ASP.NET Core remains authoritative for users, permissions, consent,
measurement records, orders, quotations, payments, support cases, and
business workflow.

Do not move core business rules or financial records into Python merely
because an AI feature uses Python.

## 2. Recommended technology choices

Choose packages based on the actual model and workload. Typical options
include:

-   FastAPI and Pydantic for HTTP APIs and schemas.
-   Uvicorn or an appropriate ASGI server.
-   PyTorch or another model runtime where required by the selected
    model.
-   OpenCV and Pillow for image processing where appropriate.
-   NumPy for numerical processing.
-   Celery, Dramatiq, RQ, or a managed queue/worker pattern for
    long-running jobs.
-   PostgreSQL only for Python-owned operational metadata if needed; do
    not duplicate ASP.NET business tables.
-   Redis or a durable broker for job coordination where justified.
-   Object storage for input and output assets.
-   pytest for tests.
-   Docker for reproducible deployment.

Do not install every listed library by default. Pin and audit
dependencies, model versions, and licenses.

## 3. Suggested project structure

``` text
tailorfit-ai/
├── pyproject.toml
├── README.md
├── Dockerfile
├── .env.example
├── app/
│   ├── main.py
│   ├── api/
│   │   ├── dependencies.py
│   │   ├── middleware/
│   │   └── v1/
│   │       ├── health.py
│   │       ├── jobs.py
│   │       ├── body_analysis.py
│   │       ├── image_processing.py
│   │       ├── recommendations.py
│   │       └── garment_assets.py
│   ├── core/
│   │   ├── config.py
│   │   ├── logging.py
│   │   ├── security.py
│   │   └── errors.py
│   ├── schemas/
│   ├── services/
│   │   ├── body_analysis/
│   │   ├── image_processing/
│   │   ├── recommendations/
│   │   └── garment_generation/
│   ├── models/
│   │   ├── model_registry.py
│   │   └── adapters/
│   ├── workers/
│   └── storage/
├── tests/
│   ├── unit/
│   ├── integration/
│   └── contract/
└── scripts/
```

Keep model-specific code behind adapters so the application can change
models without rewriting API contracts.

## 4. API and job design

Fast, predictable operations may use synchronous HTTP requests. Model
inference, video/image pipelines, and 3D generation may take too long
for a normal request/response cycle; use an asynchronous job pattern.

Example:

1.  ASP.NET Core authorizes the user and validates consent and asset
    ownership.
2.  ASP.NET Core creates a processing job and sends a request to Python
    through an authenticated internal API or broker.
3.  Python validates the request and records its own job execution
    state.
4.  A worker processes the task.
5.  Python stores the output asset and returns/publishes a result
    containing a job ID, status, asset reference, model/version
    metadata, and safe diagnostics.
6.  ASP.NET Core validates the callback/event and updates the business
    workflow.
7.  Flutter obtains the status/result from ASP.NET Core.

Example API shape (illustrative only; finalize contracts before
implementation):

``` http
POST /internal/v1/body-analysis/jobs
Authorization: Bearer <service-token>
Idempotency-Key: <unique-key>
Content-Type: application/json
```

``` json
{
  "correlationId": "trace-id",
  "subjectReference": "opaque-reference",
  "inputAssetReference": "private-object-reference",
  "consentReference": "consent-reference",
  "requestedOperation": "body-pose-estimation",
  "callbackMode": "event"
}
```

Return `202 Accepted` with a job identifier for long-running work.
Expose job status only to authorized callers. Do not place sensitive
image bytes or personal details in queue messages; pass short-lived or
service-authorized asset references.

## 5. Body measurement and computer vision safeguards

Body measurements are sensitive personal data in context and can be
inaccurate if inferred from images. Treat model output as an estimate,
not a guaranteed tailoring measurement.

-   Obtain explicit, understandable consent before image capture or
    processing.
-   Explain image requirements: camera angle, posture, clothing,
    lighting, distance, and reference scale if required by the model.
-   Record model name/version, processing timestamp, confidence/quality
    indicators, units, and limitations.
-   Distinguish user-entered measurements from AI-estimated
    measurements.
-   Require user review and/or tailor confirmation before using
    estimated measurements for garment production.
-   Provide correction workflows and preserve measurement history.
-   Avoid claiming medically or physically precise body dimensions
    without validated evidence.
-   Define retention and deletion rules for source images and derived
    data.
-   Prevent images from being used to train models unless there is
    separate, explicit authorization and a lawful basis.

## 6. 3D garment and asset processing

A rendered PNG/JPEG is a flat image; an interactive garment is a 3D
asset, commonly GLB/glTF. Do not label a flat generated image as a 3D
model.

Python may orchestrate or run a supported generation/conversion
pipeline, but a suitable model, garment representation, and licensing
must be selected and validated first.

For each asset, retain:

-   Asset ID and owner/reference.
-   Format and MIME type.
-   Storage reference, size, checksum, and creation time.
-   Generator/model name and version.
-   Source design/reference metadata where permitted.
-   Processing status and validation result.
-   Preview image and model metadata.
-   Asset access policy and retention status.

Validate file size, type, structure, texture dimensions, and model
complexity before the asset is served to a mobile viewer. Do not accept
arbitrary user-uploaded model files as trusted content.

A 3D garment viewer does not by itself guarantee physical fit, realistic
cloth drape, fabric behavior, sewing pattern correctness, or
production-ready measurements. Those require dedicated garment
simulation, pattern-making logic, and validation with real tailoring
workflows.

## 7. Security and privacy

-   Expose Python publicly only if there is a justified product
    requirement. Prefer private service networking.
-   Authenticate service-to-service requests; use short-lived
    credentials or workload identity where supported.
-   Authorize every job and asset operation.
-   Validate file type, size, checksum, ownership, and malware status.
-   Encrypt data in transit and at rest.
-   Do not log images, tokens, body measurements, or sensitive payloads.
-   Use opaque references rather than customer identifiers in queues and
    logs.
-   Restrict outbound network access where practical.
-   Store secrets outside source code.
-   Define data deletion and retention across input, intermediate,
    output, cache, and model logs.

## 8. Reliability and scaling

-   Separate API processes from GPU/CPU workers where workload requires
    it.
-   Use bounded concurrency based on CPU/GPU and memory capacity.
-   Set request, job, and model inference timeouts.
-   Make job submission idempotent.
-   Retry transient failures with limits and backoff; do not retry
    invalid inputs indefinitely.
-   Use dead-letter handling and authorized replay.
-   Track queue depth, processing duration, failure rates, model
    latency, GPU/CPU/memory use, and storage errors.
-   Support cancellation where safe.
-   Keep model artifacts versioned and deployments reproducible.

## 9. Observability

Propagate correlation and trace IDs from ASP.NET Core. Record
structured, sanitized logs with job ID, operation type, model version,
duration, outcome, and error category. Provide liveness/readiness
endpoints and metrics. Do not expose stack traces or internal model
infrastructure to mobile clients.

## 10. Testing

-   Unit-test preprocessing, validation, mapping, and business-neutral
    processing logic.
-   Use small deterministic fixtures for model adapters.
-   Integration-test object storage, broker, and API boundaries.
-   Contract-test request/response and event schemas against ASP.NET
    Core.
-   Test invalid, oversized, corrupted, and unsupported assets.
-   Test duplicate submissions, retries, cancellation, timeout, and
    worker restart.
-   Evaluate model quality against a documented dataset and acceptance
    criteria before production use.
-   Do not use real customer images in tests unless specifically
    authorized and protected.

## 11. AI assistant workflow

Before implementation, inspect the existing Python repository, model
licenses, hardware assumptions, API contracts, and deployment
environment. Identify which work is deterministic software and which
depends on an external or trained model.

Never fabricate a model capability, accuracy score, or generated 3D
result. If a suitable model has not been selected, implement a clean
adapter/interface and document the unresolved model decision.

After implementation, run formatting/linting tools selected by the
repository, type checks where configured, `pytest`, and container/build
checks where available. Report exactly what was run and what remains
unverified.

## 12. Definition of done

A Python capability is complete when its contract is documented, input
and output validation exist, security and consent controls are
addressed, jobs are observable and idempotent, relevant tests pass,
model/version provenance is recorded, and failure/retry behavior is
documented.
