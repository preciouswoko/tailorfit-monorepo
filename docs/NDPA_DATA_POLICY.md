# TailorFit Body-Scan Data Protection Policy (NDPA Checklist)

Under the **Nigeria Data Protection Act (NDPA)**, full-body scan photographs are sensitive personal data. Before public launch, enforce these controls:

1. **Explicit Informed Consent:** Show a clear consent modal before the first camera scan explaining why front/side photos are captured, that they are processed only to compute garment measurements, and how to delete them.
   - *Implemented:* consent is recorded per user with its time and policy version (`POST /api/users/me/consents`, purpose `BodyScanProcessing`, current version `2026-12-03`). `POST /api/scans` returns 428 until the user holds consent to the current version, and consent can be withdrawn (`DELETE /api/users/me/consents/BodyScanProcessing`). Bump the version in `ConsentPolicies` when this policy changes so users are asked again.
2. **Minimum Retention (Auto-Delete):** Configure a Cloudflare R2 Object Lifecycle Rule on prefix `uploads/` to **auto-delete raw scan photos after 24 hours** (or immediately after measurement extraction succeeds). Retain only numeric measurements (and optional anonymized mesh if opted in).
   - *Implemented (T41):* `ScanPhotoRetentionSweep` runs every 5 minutes with the stale-scan sweep and deletes the front and side photos of every Completed or Failed scan, then records `PhotosDeletedAtUtc`. Photos therefore live minutes after a scan finishes. Keep the 24-hour R2 lifecycle rule as a backstop for anything the sweep misses (for example a scan that never finished uploading).
3. **Strict Access Control:** Raw upload objects in R2 must remain **private** (no public bucket listing). Access only via short-lived (15-minute) pre-signed URLs. Tailors only receive numeric measurements — never raw customer photos.
4. **Right to Erasure:** Provide a "Delete My Scan Data" button in the Customer Profile screen that purges `ScanJobs` and associated R2 objects.
   - Numeric measurement sets (`MeasurementSets`, `MeasurementVersions`) are not erased by `DELETE /api/scans/me`, because a tailor may be working from them. They are erased with the account (T41b); an ended order that used one then simply shows no measurements.

## Tailor, rider and customer KYC documents

Identity documents, business registration certificates, portfolio files, customer ID uploads and optional admin confirmation attachments uploaded for KYC verification are personal data too.

- Tailor KYC documents live under `kyc/`, rider documents under `riders/{riderId}/kyc/`, customer KYC documents under `kyc/customers/{kycId}/`, and optional admin confirmation attachments under `kyc-confirmations/{subjectType}/{subjectId}/`, separate from public-facing tailor photos (`tailors/`). Keep the bucket private; don't add a lifecycle rule that deletes KYC objects while an account is active.
- Optional social media handles and a website are stored with the tailor profile as KYC evidence, under the same rule.
- Only the account owner and admins can reach a user's KYC documents (customer ID numbers are masked to the last 4 characters for the customer; full for admins). Admin confirmation attachments are strictly admin-only and never returned to customers, tailors or riders.
- Admins open KYC documents and confirmation attachments through pre-signed links that expire after 10 minutes.
- A user can delete a KYC document while their submission is Draft or Rejected, and admins can delete confirmation attachments; in every case the R2 object is deleted before the database record.

## Account security data (devices, sign-in locations, sign-in codes)

TailorFit records sign-in activity to protect accounts (T08a). It is personal data, kept to the minimum needed.

- **What:** for sign-up, sign-in (successful and failed), new devices, removed devices, sign-out-everywhere, dormancy and KYC submission: time, IP address, country from IP geolocation (only when a trusted edge header such as `CF-IPCountry` is configured), the device's own location when the user allows the app to share it (rounded to 4 decimal places, about 11 m), and a device label from the User-Agent.
- **Devices:** a list of devices that signed in (app install id or a User-Agent hash, label, first and last seen, last IP and country). Users can see and remove their devices.
- **Wrong-password counts (T41c):** how many wrong passwords in a row were tried for an account, when the last one was and until when the next must wait. For an email or phone without an account only its SHA-256 hash is kept. Deleted when the right password is used, on a password reset, or by the daily sweep a day after the last try.
- **Sign-in codes:** only a hash of each 6-digit code is stored. Codes expire after 10 minutes and the records are deleted a day later.
- **Who sees it:** the account owner (their own devices and history) and admins. Nothing is shared with other users.
- **Retention:** security events are deleted 12 months after they happen, by the daily account-security sweep. Devices and events are deleted with the account.
- **Dormancy:** accounts with no sign-in for `DORMANT_AFTER_DAYS` (default 90) are emailed and marked dormant, and payouts stay frozen until the user signs in again.

## Due diligence data (next of kin, guarantors, blacklist)

TailorFit collects due diligence details to protect customers and the business (T08b). Riders collect payments for TailorFit, so each rider gives two guarantors and at least one must pass an investigation before the rider can go online. Guarantors and next of kin are third parties: the user must tell them their details are being shared and why.

- **Next of kin:** name, relationship, phone number and address. One per user; saving again replaces it.
- **Guarantors:** name, phone, optional email, address, occupation, relationship to the user, ID type and ID number. Admins record the investigation: whether contact, ID and address were checked, notes, who decided and when.
- **Who sees it:** the user sees their own entries with ID numbers masked to the last 4 characters. Admins see everything. Tailors, customers and riders never see each other's due diligence data.
- **Retention:** a guarantor the user removes is kept, marked removed, so earlier investigations can be checked; guarantors and next of kin are kept for 2 years after the account is deleted, then permanently deleted by the account deletion sweep (T41b, see "Account deletion").
- **Blacklist:** admins can blacklist an email, phone number, ID number, app device id or bank account with a reason and evidence. Matching accounts can't sign up, sign in, renew sessions or pass tailor KYC (403), and matching people can't be guarantors. Lifting an entry keeps it with who lifted it and why. Blacklisting is a decision about a person, so the reason must be specific and the user can contest it through support.

## Fabric photos and design ideas (T38)

A customer's fabric photo and the AI concept images drawn from it (FLUX.1 [schnell]) live under the private R2 prefix `design-ideas/{ideaId}/`. Only the customer sees them through short-lived links; the Modal worker gets a 20-minute link to the photo and never any customer details.

- **Unused ideas are deleted after 30 days** (`DESIGN_IDEA_RETENTION_DAYS`). `DesignIdeaRetentionSweep` runs hourly (`DESIGN_IDEA_SWEEP_MINUTES`). It hides the idea, deletes the fabric photo and every concept slot, then deletes the record. If storage fails, the idea stays hidden and the next run retries.
- **Ideas an order or custom request used are kept** with that order or request, because both the customer and the tailor see the chosen design's pictures there. Copying the design marks the idea as used (`UsedAtUtc`). The migration marked ideas already on orders and requests.
- Catalogue cover photos shown as options belong to the tailor's design and are never deleted by this sweep.

## Shared wishlists

A customer can turn on a link that lets anyone see their wishlist and pay for an item without an account.

- **What the link shows:** the customer's first name and, for each item, the design, tailor, price and whether it can be paid for. Never the order, address, phone number, measurements or who paid.
- **Control:** the link is a random secret, off by default, and stops working when the customer stops sharing. The secret is masked in logs and traces.
- **The person paying** gives a name (shown to the customer) and an email (sent to Paystack for the receipt, never shown to the customer). The page says so before they pay. They are not sent marketing.

## Map and route providers

- **What is sent:** to price a delivery, the API sends the coordinates of the customer's pin and the tailor's shop to the route provider; during a trip it sends the rider's position and the next stop, at most about once a minute. Never names, phone numbers, street addresses or order ids.
- **Who receives it:** Google Routes when `GOOGLE_MAPS_API_KEY` is set, otherwise the OSRM server named in `OSRM_BASE_URL`, which must be one TailorFit runs or has an agreement with. The public OSRM demo server keeps requests in its logs and is not allowed for real users. With neither set, nothing is sent and deliveries can't be priced.
- **Traces:** coordinates in outgoing addresses are masked before a trace is recorded.
- **Map pictures in the app:** without a Google key, the app loads map tiles from OpenStreetMap, which sees the phone's IP address and which area is being viewed. This is for testing; choose a tile provider with an agreement before launch.

## Retention schedule (T41)

| Data | Where | Kept for | How it is deleted |
|---|---|---|---|
| Raw body-scan photos | R2 `uploads/` | Until the scan finishes (minutes) | `ScanPhotoRetentionSweep` every 5 minutes; R2 lifecycle rule (24 h) as backstop |
| Gender on accounts and measurement profiles (Male or Female, to cut clothes; the tailor on an order sees the profile's) | `Users`, `MeasurementSets` | While the account is open | The user can change it; erased with the account |
| Scan records and numeric measurements | `ScanJobs`, `MeasurementSets` | While the account is open | `DELETE /api/scans/me` erases scans; everything is erased with the account |
| Fabric photos and AI concepts of unused design ideas | R2 `design-ideas/`, `DesignIdeas` | 30 days | `DesignIdeaRetentionSweep` hourly |
| Fabric photos and concepts on orders and custom requests | R2 `design-ideas/` | Until the account is deleted | Erased with the account |
| Security events (sign-ins, IP, country, device location) | `SecurityEvents` | 12 months | Daily account-security sweep |
| Sign-in codes | `LoginChallenges` | 1 day after expiry | Daily account-security sweep |
| Wrong-password counts | `PasswordThrottles` | Until the right password, or 1 day after the last try | Daily account-security sweep |
| Error logs (error text with personal data masked, plus the email of the person affected) | `SystemErrorLogs` | 30 days (`ERROR_LOG_RETENTION_DAYS`) | `ErrorLogRetentionSweep` daily; a user's entries are erased with their account |
| Known devices | `KnownDevices` | While the account is open | Removed by the user; deleted with the account |
| Profile photos | R2 `profiles/` | While the account is open | Removed by the user (`DELETE /api/users/me/photo`); deleted with the account by `AccountDeletionSweep` |
| Profile change history (which fields changed, before/after values, timestamps) | `ProfileChangeLogs` | While the account is open | Erased with the account by `AccountDeletionSweep` |
| Customer design reviews and uploaded delivered-item photos | `DesignReviews`, `DesignReviewPhotos`, R2 `reviews/` | While the account is open | Hidden or deleted by an admin; erased with the account by `OrdersAccountErasure` |
| Rider live location | Redis GEO set | Only while the rider is online | Removed when the rider goes offline or the presence sweep takes them offline; no history is stored |
| Guarantors and next of kin | `Guarantors`, `NextOfKin` | While the account is open, then 2 years after closure (decided 19 Dec 2026, subject to legal confirmation) | Restricted to admins; export files show only the last 4 characters of a guarantor's ID number; permanently deleted by `AccountDeletionSweep` when the 2 years end |
| Tailor, rider and customer KYC documents, identity checks and admin confirmation attachments | R2 `kyc/`, `riders/*/kyc/`, `kyc-confirmations/` | While the account is open, then 2 years after closure (decided 19 Dec 2026, subject to legal confirmation) | Removed by the user while Draft or Rejected (or by an admin for confirmation attachments); restricted to admins after closure; `AccountDeletionSweep` deletes the files and records (and blanks the rider's plate and licence numbers) when the 2 years end |
| Wishlist and its share link | `Wishlists`, `WishlistItems` | Until the customer removes an item or stops sharing | Everything is erased with the account |
| Name and email of someone who pays for a customer's order from a shared wishlist | `Payments` | With the payment record, so refunds and disputes can be handled | Removed when the customer's account is deleted |
| Payout bank accounts | `PayoutAccounts` | While the account is open, then 2 years after deletion | `AccountDeletionSweep` keeps only the bank and the last four digits |
| Handover photos | R2 `handovers/` | 90 days after the order is Completed or Cancelled (decided 19 Dec 2026) | `HandoverPhotoRetentionSweep` daily (`HANDOVER_PHOTO_SWEEP_HOURS`). Kept while the order is running or Disputed, has an open support ticket, or has an unpaid fabric damage invoice. The handover record stays as custody history |
| Tailor's photos of the finished garment and of fabric going back | R2 `orders/{orderId}/` | 90 days after the order is Completed or Cancelled | Same sweep and same holds as handover photos. Seen by the customer, the tailor and admins through short-lived links, never by riders. The tailor is asked to show the garment or fabric only; the record that a photo was taken stays |
| Orders, payments, ledger | Database | As long as the law requires (period to confirm with an accountant) | Account deletion never removes transaction history, reconciliation, refunds or disputes (decided 19 Dec 2026); the customer's street address, phone, directions, map pin and notes on their orders are removed, trip pins are rounded to about 1 km, and the account name and email are anonymised |

## Account deletion (T41b)

Users delete their own account in the app (Profile > Privacy & Data > Delete my account; `POST /api/users/me/deletion`). Admin accounts can't be deleted this way.

- **Checks:** the account password and the word DELETE; the request shares the sign-in rate limit, is recorded as a `DeletionRequested` security event, and is pushed and emailed with a "cancel and change your password if this wasn't you" line.
- **Cooling-off:** the account is erased `ACCOUNT_DELETION_COOLING_OFF_DAYS` (14) after the request. The user stays signed in and can cancel (`DELETE /api/users/me/deletion`). The terms gate never blocks these endpoints.
- **What must finish first:** orders in progress (as customer or tailor), a trip under way, an unpaid fabric damage invoice, payouts or refunds not yet in the bank, a Premium plan that still renews, an open support ticket. They block the request, and the sweep waits for any that appear during the cooling-off period.
- **Automatic erasure:** `AccountDeletionSweep` runs daily (`ACCOUNT_DELETION_SWEEP_HOURS`, 24). Each module implements `IAccountErasure` (Identity contracts) with its blockers, its erasure and its purge after retention; every step is safe to repeat, and a failure is retried on the next run. After the modules, Identity deletes sessions, reset tokens, sign-in codes, devices and security events, withdraws consents (the records stay as proof), and anonymises the user (`deleted-<id>@deleted.tailorfit.invalid`, "Deleted user", no phone, an unusable password). The real email address can sign up again. A goodbye email goes to the old address.
- **Erased:** error log entries about the user; notifications, push tokens and pop-up answers; scans, scan photos, measurement sets and reminders; design ideas with their files; customer order addresses, phones, pins and notes; custom request descriptions and photos (open requests are closed); trip pins rounded and handover pins cleared; the handover PIN setting; a tailor's shop details and portfolio photos (the profile stops being Verified and every design is archived); a rider is taken offline and stops being Verified.
- **Kept:** orders, payments, refunds, payouts, ledger, invoices, subscriptions, support tickets and audit entries, linked only to the anonymised account; design records and their photos, so past orders still show what was made; scan allowance counters (no personal data); blacklist entries (fraud prevention, not tied to the account).
- **Purged 2 years after deletion:** tailor KYC documents, rider documents, plate and licence numbers, customer KYC records and documents, admin KYC confirmation attachments, guarantors, next of kin, and payout bank details down to the bank and last four digits.
- **Not yet covered:** a 3D avatar URL returned by the scan worker lives with the provider, not in TailorFit storage; the scan record that points to it is deleted. Backups are overwritten within 30 days.
