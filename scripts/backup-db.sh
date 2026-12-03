#!/usr/bin/env bash
set -euo pipefail

# Daily PostgreSQL backup to Cloudflare R2 with retention pruning
# Requires: docker, awscli (install via: sudo apt-get install -y awscli)
# Cron example (2:00 AM daily): 0 2 * * * /opt/tailorfit/scripts/backup-db.sh >> /var/log/tailorfit-backup.log 2>&1

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ENV_FILE="${SCRIPT_DIR}/../.env"

if [[ ! -f "${ENV_FILE}" ]]; then
  echo "[backup] ERROR: ${ENV_FILE} not found." >&2
  exit 1
fi

if ! command -v aws >/dev/null 2>&1; then
  echo "[backup] ERROR: aws CLI is not installed. Run: sudo apt-get install -y awscli" >&2
  exit 1
fi

set -a
# shellcheck source=/dev/null
source "${ENV_FILE}"
set +a

: "${POSTGRES_DB:?Missing POSTGRES_DB}"
: "${POSTGRES_USER:?Missing POSTGRES_USER}"
: "${R2_ACCOUNT_ID:?Missing R2_ACCOUNT_ID}"
: "${R2_ACCESS_KEY_ID:?Missing R2_ACCESS_KEY_ID}"
: "${R2_SECRET_ACCESS_KEY:?Missing R2_SECRET_ACCESS_KEY}"
: "${R2_BUCKET:?Missing R2_BUCKET}"

RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-30}"
R2_ENDPOINT="https://${R2_ACCOUNT_ID}.r2.cloudflarestorage.com"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
OUT_FILE="/tmp/tailorfit_${STAMP}.sql.gz"
trap 'rm -f "${OUT_FILE}"' EXIT

echo "[backup] Dumping PostgreSQL database ${POSTGRES_DB}..."
docker compose -f "${SCRIPT_DIR}/../docker-compose.yml" exec -T postgres   pg_dump -U "${POSTGRES_USER}" "${POSTGRES_DB}" | gzip > "${OUT_FILE}"

echo "[backup] Uploading ${OUT_FILE} to s3://${R2_BUCKET}/backups/db/..."
AWS_ACCESS_KEY_ID="${R2_ACCESS_KEY_ID}" AWS_SECRET_ACCESS_KEY="${R2_SECRET_ACCESS_KEY}" aws s3 cp "${OUT_FILE}" "s3://${R2_BUCKET}/backups/db/tailorfit_${STAMP}.sql.gz"   --endpoint-url "${R2_ENDPOINT}"

echo "[backup] Pruning backups older than ${RETENTION_DAYS} days..."
CUTOFF_DATE="$(date -u -d "${RETENTION_DAYS} days ago" +%Y-%m-%d 2>/dev/null || date -u -v-"${RETENTION_DAYS}"d +%Y-%m-%d)"
AWS_ACCESS_KEY_ID="${R2_ACCESS_KEY_ID}" AWS_SECRET_ACCESS_KEY="${R2_SECRET_ACCESS_KEY}" aws s3 ls "s3://${R2_BUCKET}/backups/db/" --endpoint-url "${R2_ENDPOINT}" | while read -r line; do
  FILE_DATE="$(echo "${line}" | awk '{print $1}')"
  FILE_NAME="$(echo "${line}" | awk '{print $4}')"
  if [[ -n "${FILE_NAME}" && "${FILE_DATE}" < "${CUTOFF_DATE}" ]]; then
    echo "[backup] Deleting old backup: ${FILE_NAME}"
    AWS_ACCESS_KEY_ID="${R2_ACCESS_KEY_ID}"     AWS_SECRET_ACCESS_KEY="${R2_SECRET_ACCESS_KEY}"     aws s3 rm "s3://${R2_BUCKET}/backups/db/${FILE_NAME}" --endpoint-url "${R2_ENDPOINT}"
  fi
done

echo "[backup] Completed successfully at ${STAMP}."
