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
- **Admin, Tailor, Rider Blueprint:** `assets/brand/tailorfit-ecosystem-design.html`.

## Stack & Folder Map
- `backend-dotnet/` — ASP.NET Core 8 Web API, EF Core + PostgreSQL 17, Redis 7, JWT Auth/RBAC, SignalR (`TailorFitHub`), Firebase Cloud Messaging (`FirebaseAdmin`), Resend email, Cloudflare R2 pre-signed URLs.
- `services-python/` — Modal serverless web endpoint (`modal_body_scan.py`) for body-scan estimation / SMPL-X 3D reconstruction.
- `web-react/` — Vite + React + TypeScript Admin & Support Portal (JWT authenticated).
- `mobile-flutter/` — Multi-role Flutter app (Customer, Tailor, Rider) with Riverpod, FCM + SignalR notifications, and `BodyScanEngine`.
- `contracts/openapi.yaml` — Shared API contract across all stacks.
- `docs/NDPA_DATA_POLICY.md` — Nigeria Data Protection Act (NDPA) policy for body-scan photos.

## Core Security & Engineering Rules
- Every API endpoint (except `/health`, `/api/auth/register`, `/api/auth/login`, and HMAC-verified `/api/scans/{id}/complete`) MUST require JWT authentication and role checks.
- SignalR `TailorFitHub` derives `userId` and `role` strictly from JWT claims — never trust client-supplied group names.
- Modal callbacks MUST fail closed when `MODAL_WEBHOOK_HMAC_SECRET` is unset, enforce a 5-minute replay window (`X-TailorFit-Timestamp`), and match URL `scanId` to body `scanId`.
- Never claim placeholder height-ratio math is a 3D mesh scan; always set `isEstimate: true` until SMPL-X inference is active.
- Update `contracts/openapi.yaml` before changing API payloads across stacks.

## Working on a task
- Tasks come from the TailorFit build planner and are done in order (T01, T02, ...).
- Branch name `task/TNN-short-name`; one PR per task; PR title starts with `TNN:`.
- If a task changes an API payload, update `contracts/openapi.yaml` in the same PR first.
- Every PR is reviewed by a different agent before Precious merges: Claude Code reviews Devin and OpenCode PRs; Devin reviews Claude Code PRs.
- Who does what: Claude Code for security, payments and cross-stack design; Devin for long UI and integration builds; OpenCode for small, well-scoped CRUD, config and screen tasks.
- CI must be green before review.
- No AI tool credited anywhere in commits, PR titles or PR descriptions (keep the existing rule).
