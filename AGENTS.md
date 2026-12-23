# TailorFit Monorepo Guide

## Design Source of Truth
- **Customer Mobile UI:** TailorFit Figma (`Mobile` page) is the source of truth.
- **Brand Identity (`assets/brand/TailorFit-Logo-Kit/`):**
  - Oxblood `#4A1424` (primary brand / dark headers)
  - Ivory `#F6EFE4` (primary background)
  - Champagne `#D9BC82` (gold on dark/oxblood surfaces)
  - Gold `#A47E3B` (gold CTAs on ivory/white surfaces)
  - Fonts: `Bodoni Moda` (headings) + `Inter` (UI body)
  - Loading indicator: rotating measuring-tape ring around stationary needle **T**.
- **Colour and type tokens in code:** Flutter `mobile-flutter/lib/shared/themes/` (`AppColors`, `AppTextStyles`, `AppTheme`); admin portal `web-react/src/styles/brand.css` (`--tf-*` variables). Never hard-code a hex colour or font in a widget or component; add a token instead. The full palette, including status colours, is in `.agents/rules/design-tokens.md`.
- **Admin, Tailor, Rider Blueprint:** `assets/brand/tailorfit-ecosystem-design.html`.

## Stack & Folder Map
- `backend-dotnet/` — ASP.NET Core 8 Web API, EF Core + PostgreSQL 17, Redis 7, JWT Auth/RBAC, SignalR (`TailorFitHub`), Firebase Cloud Messaging (`FirebaseAdmin`), Resend email, Cloudflare R2 pre-signed URLs.
- `services-python/` — Modal serverless web endpoint (`modal_body_scan.py`) for body-scan estimation / SMPL-X 3D reconstruction.
- `web-react/` — Vite + React + TypeScript Admin & Support Portal (JWT authenticated).
- `mobile-flutter/` — Multi-role Flutter app (Customer, Tailor, Rider) with Riverpod, FCM + SignalR notifications, and `BodyScanEngine`.
- `contracts/openapi.yaml` — Shared API contract across all stacks.
- `docs/NDPA_DATA_POLICY.md` — Nigeria Data Protection Act (NDPA) policy for body-scan photos.

## Core Security & Engineering Rules
- Every API endpoint MUST require JWT authentication and role checks, except `/health`, HMAC-verified `/api/scans/{id}/complete` and `/api/design-ideas/{id}/complete`, and the auth endpoints that carry their own proof: `/api/auth/register`, `/api/auth/login`, `/api/auth/refresh` (refresh token), `/api/auth/password-reset/request` (always 202) and `/api/auth/password-reset/confirm` (reset token), `/api/auth/login/verify` (emailed sign-in code), `/api/payments/paystack/webhook` (HMAC-SHA512 signature with the Paystack secret key, fails closed when unset, payment confirmed with Paystack's verify API before money is recorded), plus the read-only `GET /api/legal/documents/current` (public terms text shown before sign-up) and `GET /api/content/onboarding` (public onboarding slide images shown before sign-in), and `POST /api/client-errors` (error reports from the app and portal, including failed sign-ins; own per-address rate limit, 16 KB, text masked, returns nothing), and the three shared-wishlist endpoints for people without an account, `GET /api/shared-wishlists/{shareToken}`, `POST /api/shared-wishlists/{shareToken}/items/{designId}/payments` and `GET /api/shared-wishlists/{shareToken}/payments/{paymentReference}` (the random secret in the link the customer shared is the proof and the customer can turn it off; rate limited per address; the amount always comes from the customer's order).
- SignalR `TailorFitHub` derives `userId` and `role` strictly from JWT claims — never trust client-supplied group names.
- Modal callbacks MUST fail closed when `MODAL_WEBHOOK_HMAC_SECRET` is unset, enforce a 5-minute replay window (`X-TailorFit-Timestamp`), and match URL `scanId` to body `scanId`.
- Never claim placeholder height-ratio math is a 3D mesh scan; always set `isEstimate: true` until SMPL-X inference is active.
- Update `contracts/openapi.yaml` before changing API payloads across stacks.

## Architecture standards (mandatory)
- All code follows [`docs/standards/`](docs/standards/README.md): clean code and SOLID (00), ASP.NET Core modular monolith / Clean Architecture (01), Python AI (02), microservices only when justified (03), end-to-end architecture (04), Flutter feature-first clean architecture (05).
- Before writing or reviewing code, read `docs/standards/README.md` and the standard for each stack you touch; read 04 for cross-stack work.
- The README lists where the repo doesn't match the standards yet and which task fixes each gap. Don't fix those gaps inside unrelated tasks.
- If a requirement conflicts with a standard, say so in the PR and get Precious's decision (or an ADR in `docs/adr/`) before deviating.
- Reviews check every PR against the review checklist in `docs/standards/README.md`.

## Working on a task
- Tasks come from the TailorFit build planner and are done in order (T01, T02, ...).
- Branch name `task/TNN-short-name`; one PR per task; PR title starts with `TNN:`.
- If a task changes an API payload, update `contracts/openapi.yaml` in the same PR first.
- Every PR is reviewed by a different agent before Precious merges: Claude Code reviews Antigravity and OpenCode PRs; Antigravity reviews Claude Code PRs.
- Who does what: Claude Code for security, payments and cross-stack design; Google Antigravity for long UI and integration builds (it replaced Devin in December 2026); OpenCode for small, well-scoped CRUD, config and screen tasks.
- Antigravity also loads the scoped rules in `.agents/rules/` (Flutter, admin portal, design tokens). Keep them in step with this file.
- CI must be green before review.
- No AI tool credited anywhere in commits, PR titles or PR descriptions (keep the existing rule).
