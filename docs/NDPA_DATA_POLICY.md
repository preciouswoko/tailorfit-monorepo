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

## Account security data (devices, sign-in locations, sign-in codes)

TailorFit records sign-in activity to protect accounts (T08a). It is personal data, kept to the minimum needed.

- **What:** for sign-up, sign-in (successful and failed), new devices, removed devices, sign-out-everywhere, dormancy and KYC submission: time, IP address, country from IP geolocation (only when a trusted edge header such as `CF-IPCountry` is configured), the device's own location when the user allows the app to share it (rounded to 4 decimal places, about 11 m), and a device label from the User-Agent.
- **Devices:** a list of devices that signed in (app install id or a User-Agent hash, label, first and last seen, last IP and country). Users can see and remove their devices.
- **Sign-in codes:** only a hash of each 6-digit code is stored. Codes expire after 10 minutes and the records are deleted a day later.
- **Who sees it:** the account owner (their own devices and history) and admins. Nothing is shared with other users.
- **Retention:** security events are deleted 12 months after they happen, by the daily account-security sweep. Devices and events are deleted with the account.
- **Dormancy:** accounts with no sign-in for `DORMANT_AFTER_DAYS` (default 90) are emailed and marked dormant, and payouts stay frozen until the user signs in again.

## Due diligence data (next of kin, guarantors, blacklist)

TailorFit collects due diligence details to protect customers and the business (T08b). Riders collect payments for TailorFit, so each rider gives two guarantors and at least one must pass an investigation before the rider can go online. Guarantors and next of kin are third parties: the user must tell them their details are being shared and why.

- **Next of kin:** name, relationship, phone number and address. One per user; saving again replaces it.
- **Guarantors:** name, phone, optional email, address, occupation, relationship to the user, ID type and ID number. Admins record the investigation: whether contact, ID and address were checked, notes, who decided and when.
- **Who sees it:** the user sees their own entries with ID numbers masked to the last 4 characters. Admins see everything. Tailors, customers and riders never see each other's due diligence data.
- **Retention:** a guarantor the user removes is kept, marked removed, so earlier investigations can be checked; removed guarantors and next of kin are deleted with the account. The T34 review sets a fixed retention period after an account closes.
- **Blacklist:** admins can blacklist an email, phone number, ID number, app device id or bank account with a reason and evidence. Matching accounts can't sign up, sign in, renew sessions or pass tailor KYC (403), and matching people can't be guarantors. Lifting an entry keeps it with who lifted it and why. Blacklisting is a decision about a person, so the reason must be specific and the user can contest it through support.
