#!/usr/bin/env bash
# Deploys a commit to the free staging server (T44b) and rolls back if /health doesn't answer.
# Usage on the server:  bash /opt/tailorfit/ops/deploy/deploy.sh [git-ref]     (default: origin/main)
# The deploy-staging GitHub workflow runs this over SSH after CI passes on main.
set -euo pipefail

APP_DIR="${APP_DIR:-/opt/tailorfit}"
REF="${1:-origin/main}"
HEALTH_TIMEOUT_SECONDS="${HEALTH_TIMEOUT_SECONDS:-300}"
cd "${APP_DIR}"

if [[ ! -f .env ]]; then
  echo "[deploy] ERROR: ${APP_DIR}/.env is missing. Copy ops/deploy/staging.env.example and fill it in." >&2
  exit 1
fi
if grep -q 'CHANGE_ME' .env; then
  echo "[deploy] ERROR: .env still has CHANGE_ME values:" >&2
  grep -n 'CHANGE_ME' .env | cut -d= -f1 >&2
  exit 1
fi
# Value only: drop surrounding quotes, any trailing "# comment" and whitespace.
APP_DOMAIN="$(grep -E '^APP_DOMAIN=' .env | tail -1 | cut -d= -f2- | sed -E 's/[[:space:]]+#.*$//; s/^"([^"]*)".*$/\1/; s/[[:space:]]//g')"
if [[ -z "${APP_DOMAIN}" || "${APP_DOMAIN}" == "localhost" ]]; then
  echo "[deploy] ERROR: set APP_DOMAIN in .env to the server's free subdomain." >&2
  exit 1
fi

compose() {
  docker compose -f docker-compose.yml -f docker-compose.staging.yml --profile monitoring "$@"
}

healthy() {
  local deadline=$((SECONDS + HEALTH_TIMEOUT_SECONDS))
  while (( SECONDS < deadline )); do
    if curl -fsS --max-time 5 --resolve "${APP_DOMAIN}:443:127.0.0.1" "https://${APP_DOMAIN}/health" >/dev/null 2>&1; then
      return 0
    fi
    sleep 5
  done
  return 1
}

up_at() {
  git checkout --quiet --detach "$1"
  compose build --pull
  compose up -d --remove-orphans
}

PREVIOUS="$(git rev-parse HEAD)"
git fetch --quiet origin
TARGET="$(git rev-parse "${REF}")"
echo "[deploy] ${PREVIOUS:0:7} -> ${TARGET:0:7}"

if [[ "${SKIP_BACKUP:-false}" != "true" ]] && grep -qE '^R2_ACCOUNT_ID="?[^" ]+' .env && compose ps --status running postgres | grep -q postgres; then
  echo "[deploy] Backing up the database before migrations run..."
  bash scripts/backup-db.sh || { echo "[deploy] ERROR: backup failed, not deploying." >&2; exit 1; }
fi

up_at "${TARGET}"
if healthy; then
  echo "[deploy] Healthy at https://${APP_DOMAIN}/health on ${TARGET:0:7}."
  docker image prune -f >/dev/null
  exit 0
fi

echo "[deploy] /health did not answer within ${HEALTH_TIMEOUT_SECONDS}s. Recent API logs:" >&2
compose logs --tail 60 api >&2 || true
if [[ "${PREVIOUS}" == "${TARGET}" ]]; then
  echo "[deploy] Nothing to roll back to." >&2
  exit 1
fi
echo "[deploy] Rolling back to ${PREVIOUS:0:7}. A migration that already ran is not undone: restore the backup if needed." >&2
up_at "${PREVIOUS}"
healthy && echo "[deploy] Rolled back and healthy." >&2 || echo "[deploy] Rollback is not healthy either. See ops/deploy/README.md." >&2
exit 1
