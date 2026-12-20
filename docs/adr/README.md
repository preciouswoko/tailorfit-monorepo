# Architecture decision records

One short file per decision: `NNNN-title.md` with **Status** (Proposed / Accepted / Superseded), **Context**, **Decision**, **Consequences**. Precious approves; the PR that needs the decision adds the ADR first.

Decisions still to record (from the standards and the build planner):

- Payment provider and reconciliation rules (planner suggests Paystack) — before T16
- When customers pay and commission split — before T16
- Maps and geocoding provider — before T20
- One multi-role app or separate apps — before T05
- ~~AI model/provider for design suggestions and images~~ — recorded in [0001](0001-design-idea-images.md) (T38)
- Body-measurement model, licence and accuracy criteria — proposed in [0002](0002-body-measurement-model.md) (T39)
- Observability, structured logging, and crash reporting — proposed in [0003](0003-observability.md) (T40)
- Hosting/cloud provider and region, backups — free-tier staging proposed in [0004](0004-hosting.md) (T44b); production still to decide before T45
- Message broker and delivery semantics, if any — when first needed
- Support case categories, severity and SLA calendar — before T26
- Data retention, export and deletion policy details (see `docs/NDPA_DATA_POLICY.md`) — before T28
