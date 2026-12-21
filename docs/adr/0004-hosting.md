# ADR 0004: Free-tier-first hosting for staging and closed testing

- **Status:** Proposed
- **Date:** 2026-12-20
- **Deciders:** Precious Woko

## Context

TailorFit has no budget for infrastructure until the closed beta proves the product. We still need a staging environment that testers can reach from their phones: the ASP.NET Core API, PostgreSQL 17, Redis 7, the body-scan worker, monitoring, the admin portal, push notifications, email, payments in test mode, and file storage.

The repo is already built for one Linux host running `docker-compose.yml` behind Caddy, with backups to Cloudflare R2 (`scripts/backup-db.sh`). The body-scan worker (`services-python/modal_body_scan.py`) runs on Modal, which bills GPU and CPU seconds after a monthly free credit.

Free allowances checked on 20 December 2026:

| Service | Free allowance | Catch |
|---|---|---|
| Oracle Cloud Always Free, Ampere A1 | 2 OCPUs and 12 GB memory in total (cut from 4 and 24 in June 2026), 200 GB block storage, 10 TB a month outbound | Card needed to sign up (not charged). Instances idle for 7 days (CPU, network and memory all under 20%) may be reclaimed. Arm capacity is sometimes short in a region. |
| Cloudflare Pages | Static sites with free builds and bandwidth | None for an admin portal |
| Cloudflare R2 | 10 GB-month storage, free egress | Card needed to turn on R2 |
| Firebase (Spark) | Cloud Messaging, Crashlytics and App Distribution free | None for testing |
| Paystack | Test mode is free | Live mode needs business onboarding |
| Gmail SMTP | About 500 messages a day with an app password | Personal sender address; fine for testers, not for launch |
| DuckDNS | Free subdomain, works with Let's Encrypt | Shared parent domain |
| Render (fallback) | 750 free instance hours a month | Sleeps after 15 minutes idle, about a minute to wake |
| Neon (fallback) | 1 GB Postgres per project, 100 compute hours a month | Suspends after 5 minutes idle |
| Upstash (fallback) | 256 MB Redis, 500,000 commands a month | Command cap |
| Modal (fallback scan worker) | $30 of compute credit a month on the Starter plan | Usage above the credit is billed |
| GitHub Actions, private repo | About 2,000 Linux minutes a month ($12 of included usage) | macOS minutes cost about 10 times as much; environments need a paid plan on private repos |

## Decision

1. **Staging runs on one Oracle Cloud Always Free Ampere A1 server** (2 OCPUs, 12 GB, Ubuntu 24.04 arm64), using the repo's Docker setup with `docker-compose.staging.yml`: Caddy, the API, Postgres, Redis, the LGTM monitoring stack and a **self-hosted scan worker** (`services-python/scan_server.py`, same contract and checks as the Modal endpoint, never published outside the compose network). The server builds the images itself (`ops/deploy/deploy.sh`), so no container registry or arm64 build runners are needed.
2. **The admin portal is on Cloudflare Pages** (`web-react`, `VITE_API_BASE_URL` pointing at the staging API).
3. **Free subdomain from DuckDNS** for the API, with Caddy's automatic HTTPS. The admin portal uses its `pages.dev` address.
4. **Firebase** for push notifications, crash reports and Android App Distribution. **Android only** for now: a signed release APK pointed at staging, built by a manual workflow. iOS, the Play Console and the Apple Developer Program are deferred until the public beta.
5. **Paystack test mode** on staging. **Email over Gmail SMTP** with an app password, through a new `SmtpEmailChannel` used only when `RESEND_API_KEY` is empty. Resend comes back once there is a domain.
6. **Cloudflare R2** for photos, KYC documents and database backups.
7. **Fallback if Oracle refuses the card or has no Arm capacity:** API on Render (Docker, free), Postgres on Neon, Redis on Upstash, scan worker on Modal's free monthly credit, R2 and Pages unchanged.
8. **Production stays undecided.** It needs paid hosting, a real domain and live Paystack. This ADR is revisited before the closed beta (T45).

## Consequences

- Staging costs ₦0 a month as long as usage stays inside the allowances. Oracle and Cloudflare each need a card to verify identity.
- One small server holds everything. Memory is capped per container (about 7.5 GB of 12 GB in total) so a runaway service can't take the server down. Builds take longer on 2 Arm cores.
- Staging is not production-grade: no redundancy, Oracle may reclaim an idle instance, and the DuckDNS subdomain is shared. Never put real customer data, live keys or real identity documents on it.
- Design idea images (FLUX on a Modal GPU) stay off; customers get catalogue matches only.
- Google Maps needs a Google Cloud billing account, so staging runs without it: customers choose self-pickup and drop map pins by hand.
- GitHub environments aren't available on a free private repo, so the deploy and APK workflows read repository secrets and variables.
- Backups are the existing nightly `scripts/backup-db.sh` to R2. Encryption, a separate backup bucket and the restore drill remain in T44b's open work.
