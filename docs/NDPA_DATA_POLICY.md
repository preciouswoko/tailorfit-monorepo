# TailorFit Body-Scan Data Protection Policy (NDPA Checklist)

Under the **Nigeria Data Protection Act (NDPA)**, full-body scan photographs are sensitive personal data. Before public launch, enforce these controls:

1. **Explicit Informed Consent:** Show a clear consent modal before the first camera scan explaining why front/side photos are captured, that they are processed only to compute garment measurements, and how to delete them.
2. **Minimum Retention (Auto-Delete):** Configure a Cloudflare R2 Object Lifecycle Rule on prefix `uploads/` to **auto-delete raw scan photos after 24 hours** (or immediately after measurement extraction succeeds). Retain only numeric measurements (and optional anonymized mesh if opted in).
3. **Strict Access Control:** Raw upload objects in R2 must remain **private** (no public bucket listing). Access only via short-lived (15-minute) pre-signed URLs. Tailors only receive numeric measurements — never raw customer photos.
4. **Right to Erasure:** Provide a "Delete My Scan Data" button in the Customer Profile screen that purges `ScanJobs` and associated R2 objects.
