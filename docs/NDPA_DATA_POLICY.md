# TailorFit Body-Scan Data Protection Policy (NDPA Checklist)

Under the **Nigeria Data Protection Act (NDPA)**, full-body scan photographs are sensitive personal data. Before public launch, enforce these controls:

1. **Explicit Informed Consent:** Show a clear consent modal before the first camera scan explaining why front/side photos are captured, that they are processed only to compute garment measurements, and how to delete them.
   - *Implemented:* consent is recorded per user with its time and policy version (`POST /api/users/me/consents`, purpose `BodyScanProcessing`, current version `2026-12-03`). `POST /api/scans` returns 428 until the user holds consent to the current version, and consent can be withdrawn (`DELETE /api/users/me/consents/BodyScanProcessing`). Bump the version in `ConsentPolicies` when this policy changes so users are asked again.
2. **Minimum Retention (Auto-Delete):** Configure a Cloudflare R2 Object Lifecycle Rule on prefix `uploads/` to **auto-delete raw scan photos after 24 hours** (or immediately after measurement extraction succeeds). Retain only numeric measurements (and optional anonymized mesh if opted in).
3. **Strict Access Control:** Raw upload objects in R2 must remain **private** (no public bucket listing). Access only via short-lived (15-minute) pre-signed URLs. Tailors only receive numeric measurements — never raw customer photos.
4. **Right to Erasure:** Provide a "Delete My Scan Data" button in the Customer Profile screen that purges `ScanJobs` and associated R2 objects.
   - *Open:* numeric measurement sets (`MeasurementSets`, `MeasurementVersions`, including versions copied from scans) are not erased by `DELETE /api/scans/me`. Versions may be attached to orders, so erasing them needs an order-aware rule; this is part of the T34 security and NDPA review.

## Tailor KYC documents

Identity documents, business registration certificates and portfolio files uploaded for tailor verification are personal data too.

- They live under the R2 prefix `kyc/`, separate from public-facing tailor photos (`tailors/`). Keep the bucket private; don't add a lifecycle rule that deletes `kyc/` objects while a tailor is active.
- Optional social media handles and a website are stored with the profile as KYC evidence, under the same rule.
- Only the tailor and admins can reach them. Customers never see KYC data, social handles, street addresses or coordinates (`GET /api/tailors/{id}` returns city, region and country only).
- Admins open documents through pre-signed links that expire after 10 minutes (`GET /api/admin/tailors/{id}`).
- A tailor can delete a document while their profile is Draft or Rejected; the R2 object is deleted before the record.
