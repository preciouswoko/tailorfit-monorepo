# TailorFit Monorepo

Complete multi-stack starter for **TailorFit** (Customer, Tailor, Rider Flutter apps + Admin/Support React Portal + ASP.NET Core 8 API + Modal Body Scan).

## Quick Start (Local / Single VM)
1. Copy `.env.example` to `.env` and set strong `POSTGRES_PASSWORD`, `JWT_SECRET` (32+ chars), and `MODAL_WEBHOOK_HMAC_SECRET`. The API refuses the example `JWT_SECRET` and `BOOTSTRAP_ADMIN_PASSWORD` when `ASPNETCORE_ENVIRONMENT` is not `Development`, so set it to `Production` on deployments.
2. Start core services:
   ```bash
   docker compose up -d --build
   ```
3. Run frontends locally:
   - **Admin Web:** `cd web-react && npm install && npm run dev`
   - **Mobile Apps:** `cd mobile-flutter && flutter create . && flutter pub get && flutter run`
   - **Body Scan Worker:** `cd services-python && modal deploy modal_body_scan.py`

## Free staging and Android test builds
Staging runs for ₦0 on one Oracle Cloud Always Free server, with the admin portal on Cloudflare Pages and Android test builds sent through Firebase App Distribution. Setup, account by account: [`ops/deploy/free-tier-setup-guide.md`](ops/deploy/free-tier-setup-guide.md). Runbook: [`ops/deploy/README.md`](ops/deploy/README.md). Decision: [`docs/adr/0004-hosting.md`](docs/adr/0004-hosting.md).

## Database
- **Add a migration:** run `dotnet tool restore`, then `cd backend-dotnet && dotnet ef migrations add <Name>`. The API applies pending migrations on startup with `db.Database.Migrate()`.
- **Apply manually:** `cd backend-dotnet && dotnet ef database update`.
- **Seed dev data:** set `SEED_DEV_DATA=true` and `SEED_DEV_PASSWORD=<password>` before starting in Development. Seeding ensures 8 dev users exist (1 admin, 3 tailors, 2 riders, 2 customers) and is safe to run again.
- **Reset local data:** `docker compose down -v` then `docker compose up -d --build`. This deletes the local Postgres and Redis volumes.

## Brand, Design & Compliance Docs
- Official Logo Kit: `assets/brand/TailorFit-Logo-Kit/`
- Interactive Admin/Tailor/Rider Prototype: `assets/brand/tailorfit-ecosystem-design.html`
- NDPA Body-Scan Photo Privacy Policy: `docs/NDPA_DATA_POLICY.md`

## Contributing
Tasks come from the TailorFit build planner and are done in order. See [AGENTS.md](AGENTS.md) for shared rules and use the [PR template](.github/pull_request_template.md); branch `task/TNN-short-name`, one PR per task, title `TNN: ...`, CI green before review.
