# T41 Security and NDPA review

**Date:** 19 December 2026 · **Scope:** `backend-dotnet/` (all 14 modules), `Caddyfile`, `contracts/openapi.yaml`, `docs/NDPA_DATA_POLICY.md`. The mobile app and admin portal were read only where they call the API. Monitoring and crash reporting (T40) were left out because that work is happening in parallel.

## Summary

The backend is in good shape for a closed beta. Every endpoint has an auth rule, ownership is checked server-side, webhooks fail closed with constant-time signature checks, and the SignalR hub takes groups only from the JWT. This review fixed the gaps it could close inside one task and lists the rest with a recommended next task.

**Fixed in this PR**

| # | Finding | Severity | Fix |
|---|---|---|---|
| 1 | Only sign-in was rate limited. Sign-up, password reset, session refresh and the calls that reach Paystack had no limit, so card testing, bank account lookups by brute force and reset-email flooding were possible. | High | Named policies in `BuildingBlocks/Api/RateLimiting.cs`: `account` (sign-up, both reset steps) and `login` per address at `AUTH_RATE_LIMIT_PER_MINUTE` (10); `session` (refresh) per address at `SESSION_RATE_LIMIT_PER_MINUTE` (60); `payments` (start payment, Premium checkout, set payout account) per user at `PAYMENT_RATE_LIMIT_PER_MINUTE` (10); `payment-status` (check a payment, which the app polls every 2 seconds for a minute) per user at `PAYMENT_STATUS_RATE_LIMIT_PER_MINUTE` (60). 429 carries `Retry-After: 60`. |
| 2 | Raw body-scan photos stayed in R2 after the scan finished. The NDPA policy relied only on an R2 lifecycle rule that lives outside the repo and can't be checked. | High | `ScanPhotoRetentionSweep` deletes the photos of every finished scan every 5 minutes and records `PhotosDeletedAtUtc`. Existing finished scans are cleared on the first run. |
| 3 | Fabric photos and AI concept images were kept forever. | Medium | `DesignIdeaRetentionSweep` deletes unused ideas and their files after 30 days. Ideas copied onto an order or custom request are kept with it. |
| 4 | Design suggestions (T38) could offer designs from a blacklisted tailor. | Medium | `SuggestDesigns` screens tailors through `TailorBlacklistScreen`, shared with tailor matching (T30). |
| 5 | A customer could still place a new order with a blacklisted tailor, from the catalogue or from a quote they sent before being blacklisted. | Medium | `IDesignCatalogue.FindOrderableAsync` returns null for a blacklisted tailor (400), and a quote's order checks `ITailorDirectory.IsBlacklistedAsync` (409). |
| 6 | Nothing stopped a future endpoint from shipping without an auth rule or a role-matrix test. | Medium | `EndpointCoverageTests` reads every mapped endpoint. It fails when an anonymous endpoint isn't on the AGENTS.md public list, or a protected one has no `RoleMatrixTests` row. Every current endpoint passes. |
| 7 | No browser security headers on the API or admin portal. | Low | Caddy now sends HSTS, `nosniff`, `X-Frame-Options: DENY`, a referrer policy and a permissions policy, and drops the `Server` header. |

**Checked and fine**

- **Auth on every endpoint:** checked by reflection, as above. The anonymous endpoints are exactly the AGENTS.md list.
- **JWT:** issuer, audience, lifetime (30 s skew) and signing key validated. Access tokens last 15 minutes. Refresh tokens rotate and reuse revokes the family.
- **Webhooks:** Modal scan and design-idea callbacks and the Paystack webhook fail closed when the secret is unset, compare with `CryptographicOperations.FixedTimeEquals`, enforce the 5-minute replay window (Modal), and match the URL id to the body id. Paystack payments are confirmed with the verify API before money is recorded.
- **SignalR:** `TailorFitHub` is `[Authorize]`, and user and role groups come only from JWT claims. Clients can't join groups.
- **Object storage:** private bucket, pre-signed links of 10 to 20 minutes, separate prefixes per purpose. Tailors never get customer photos, and riders never get measurements.
- **Logs:** no emails, phones, tokens, codes or measurements are logged. Only ids and counts appear.
- **Blacklist:** enforced at sign-up, sign-in, refresh, profile changes, rider online, dispatch, payouts, tailor matching, and now suggestions and order placement.
- **Rider location:** kept only in Redis while the rider is online, with no history.

## Open findings (not fixed here)

| # | Finding | Severity | Recommendation |
|---|---|---|---|
| A | **No account deletion.** Precious made this the next task. The NDPA gives a right to erasure, and the policy promises that devices, next of kin, guarantors and KYC files are "deleted with the account", but no flow exists. | High | **Next security task (T41b, Claude):** `DELETE /api/users/me` with a cooling-off period. It erases or anonymises the profile, devices, scans, measurement sets not on open orders, next of kin and KYC files. It keeps orders, the ledger and guarantor records for the retention period Precious sets. |
| B | **Measurement sets can't be erased.** This was open from T02c. Versions are referenced by orders (`Orders.MeasurementVersionId`). | Medium | Part of T41b: copy the version's numbers onto the order when it is placed, then erase sets freely. |
| C | ~~Handover photos are kept forever.~~ | Medium | **Fixed in this PR** after Precious's decision: `HandoverPhotoRetentionSweep` deletes them 90 days after the order ends, unless it is disputed, has an open ticket or an unpaid fabric invoice. |
| D | **Retention after closure.** | Medium | **Decided 19 Dec 2026:** 2 years after closure for KYC, guarantor and identity records (subject to legal confirmation), restricted access, then permanent deletion. Financial and order records are kept as the law requires, with personal details restricted or anonymised. Implemented with account deletion (T41b). |
| E | **Sign-in is limited per address only.** Nigerian mobile networks share addresses (CGNAT), so 10 a minute can lock out many people at once, while guessing spread over many addresses isn't slowed. | Medium | Add a per-account failed-password counter with growing delays, then raise the per-address limit. |
| F | **Blacklisted tailors still appear in catalogue browsing** (`/api/designs`, best sellers, tailor profile). New orders are now refused. | Low | Admins should reject or suspend a tailor's profile when they blacklist them. Or screen listings with `TailorBlacklistScreen` once tailor volume makes the extra lookups cheap enough. |
| G | **Body scans and measurement sets are open to every role**, including Tailor, Rider and Admin. Each person only reaches their own data. | Low | Restrict `POST /api/scans` to Customer unless tailors will record measurements for walk-in clients. |
| H | **The scan worker request includes the user id** (`ScanWorkRequest.UserId`). The design-idea worker gets no customer details. | Low | Drop `userId` from the Modal payload if `modal_body_scan.py` doesn't need it. |

## How this was tested

CI is blocked by GitHub billing, so everything ran locally with .NET 8.0.134 and Docker (Testcontainers, PostgreSQL 17). See the PR for the commands and results.
