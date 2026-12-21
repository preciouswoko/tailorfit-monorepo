# Staging deploy runbook (free tier, T44b)

Staging runs on one Oracle Cloud Always Free Ampere A1 server (2 OCPUs, 12 GB, Ubuntu 24.04 arm64). The admin portal is on Cloudflare Pages. Why: [`docs/adr/0004-hosting.md`](../../docs/adr/0004-hosting.md). First-time setup, account by account: [`free-tier-setup-guide.md`](free-tier-setup-guide.md).

## What runs where

| Piece | Where | Notes |
|---|---|---|
| Caddy (HTTPS) | Server, ports 80 and 443 | `ops/deploy/Caddyfile.staging`: API routes only, plus a static page for password reset links |
| API (`backend-dotnet`) | Server, compose network | Applies EF Core migrations on start |
| Scan worker (`services-python/scan_server.py`) | Server, compose network only | Same checks as the Modal endpoint; 1 job at a time, 8 queued at most |
| Postgres 17, Redis 7 | Server, compose network only | Never published to the host |
| Grafana LGTM (monitoring profile) | Server, `127.0.0.1:3000` only | Open through an SSH tunnel |
| Admin portal (`web-react`) | Cloudflare Pages | `VITE_API_BASE_URL` set in Pages; `public/_redirects` and `public/_headers` |
| Files and backups | Cloudflare R2 bucket `tailorfit-staging` | Private; the API hands out pre-signed URLs |
| Push, crash reports, app distribution | Firebase project `tailorfit-staging` | Admin key at `/opt/tailorfit/secrets/firebase-adminsdk.json` |

Compose files: `docker-compose.yml` plus `docker-compose.staging.yml` (memory limits, log rotation, scan worker, no `web` container, Grafana on loopback). Needs Docker Compose 2.24.4 or newer.

## Files on the server

- `/opt/tailorfit`: a clone of the repo, checked out at the deployed commit.
- `/opt/tailorfit/.env`: all settings and secrets (`chmod 600`), from `ops/deploy/staging.env.example`. Never committed.
- `/opt/tailorfit/secrets/`: secret files mounted read-only into the API at `/run/secrets`.
- `~/.ssh/tailorfit_deploy`: read-only GitHub deploy key. `~/.ssh/github_actions`: key the deploy workflow uses to reach the server.

## Deploy

Automatic: when "TailorFit CI" passes on `main`, the **Deploy staging** workflow SSHes in and runs `ops/deploy/deploy.sh <commit>`. It skips with a notice until the `STAGING_SSH_*` secrets exist.

By hand, on the server:
```bash
bash /opt/tailorfit/ops/deploy/deploy.sh             # latest origin/main
bash /opt/tailorfit/ops/deploy/deploy.sh 1a2b3c4     # a specific commit
```

`deploy.sh` refuses to run while `.env` has a `CHANGE_ME` value, backs up the database to R2 when R2 is configured and Postgres is running, checks out the commit, builds the images on the server, starts them, and waits up to 5 minutes for `https://$APP_DOMAIN/health`. If health fails it prints the API logs and goes back to the previous commit.

## Roll back

Run `deploy.sh` with the last good commit. A migration that already ran is **not** undone by a rollback; if it changed data in a way the old code can't read, restore the backup taken just before the deploy (below).

## Backups and restore

- Nightly at 02:00 UTC (cron, installed by `server-setup.sh`) and before every deploy: `scripts/backup-db.sh` dumps Postgres, gzips it and uploads it to `s3://tailorfit-staging/backups/db/`, keeping `BACKUP_RETENTION_DAYS` (14 on staging). Log: `~/tailorfit-backup.log`.
- Restore by hand until T44b's restore script lands:
  ```bash
  cd /opt/tailorfit && set -a && . ./.env && set +a
  AWS_ACCESS_KEY_ID=$R2_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY=$R2_SECRET_ACCESS_KEY \
    aws s3 cp s3://$R2_BUCKET/backups/db/<file>.sql.gz /tmp/restore.sql.gz \
    --endpoint-url https://$R2_ACCOUNT_ID.r2.cloudflarestorage.com
  docker compose -f docker-compose.yml -f docker-compose.staging.yml stop api
  docker compose exec -T postgres psql -U "$POSTGRES_USER" -c "DROP DATABASE \"$POSTGRES_DB\" WITH (FORCE);" postgres
  docker compose exec -T postgres psql -U "$POSTGRES_USER" -c "CREATE DATABASE \"$POSTGRES_DB\";" postgres
  gunzip -c /tmp/restore.sql.gz | docker compose exec -T postgres psql -U "$POSTGRES_USER" "$POSTGRES_DB"
  rm /tmp/restore.sql.gz
  bash ops/deploy/deploy.sh "$(git rev-parse HEAD)"
  ```
- Still open in T44b: encrypting backups, a backup bucket separate from uploads, and a scripted restore drill.

## Logs and monitoring

- Container logs: `cd /opt/tailorfit && docker compose -f docker-compose.yml -f docker-compose.staging.yml logs -f api` (or `scan`, `caddy`). Docker rotates them at 10 MB x 5.
- Grafana, from a computer: `ssh -i <key> -L 3000:127.0.0.1:3000 ubuntu@<server ip>`, then open `http://localhost:3000`. Change the default `admin` password on first sign-in. Dashboards and alert rules come from `ops/monitoring/` (T40).
- Crash reports: Firebase console > Crashlytics.

## Server hardening (done by `server-setup.sh`)

- SSH keys only, password sign-in off.
- Firewall: Oracle's security list and the server's iptables allow only 22, 80 and 443. Postgres, Redis, the scan worker and Grafana are never published.
- Unattended security updates.
- Docker log rotation, a 4 GB swap file, and memory limits per container (about 7.5 GB of 12 GB in total).

## Rotate a secret

1. Change it in `/opt/tailorfit/.env` (or replace the file in `secrets/`).
2. `bash /opt/tailorfit/ops/deploy/deploy.sh "$(git -C /opt/tailorfit rev-parse HEAD)"` to restart on the same commit.
3. `JWT_SECRET` signs everyone out. `MODAL_API_TOKEN` and `MODAL_WEBHOOK_HMAC_SECRET` are shared by the API and the scan worker, which restart together. A new Paystack key also needs the webhook URL checked in the Paystack dashboard.

## If the server's IP changes

Oracle keeps the public IP while the instance exists, even across reboots, but a stop and start can change it. Update it at DuckDNS (step 3 of the guide) and in the `STAGING_SSH_HOST` secret.

## Android test builds

**Actions > Android staging APK > Run workflow** builds a signed release APK pointed at `STAGING_API_BASE_URL`, attaches it to the run, and sends it to the Firebase App Distribution group `testers`. Secrets and variables it reads: guide step 10.
