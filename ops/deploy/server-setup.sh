#!/usr/bin/env bash
# One-time setup of the free staging server (T44b): Oracle Cloud Always Free Ampere A1, Ubuntu 24.04 (arm64).
# Run as the default "ubuntu" user:  bash server-setup.sh
# Idempotent: safe to run again. See ops/deploy/README.md for what it does and why.
set -euo pipefail

APP_DIR="${APP_DIR:-/opt/tailorfit}"
REPO_SSH="${REPO_SSH:-git@github.com:preciouswoko/tailorfit-monorepo.git}"
DEPLOY_KEY="${HOME}/.ssh/tailorfit_deploy"

echo "[setup] Updating packages and turning on automatic security updates..."
sudo apt-get update -y
sudo DEBIAN_FRONTEND=noninteractive apt-get upgrade -y
sudo DEBIAN_FRONTEND=noninteractive apt-get install -y ca-certificates curl git unattended-upgrades iptables-persistent openjdk-17-jre-headless
sudo dpkg-reconfigure -f noninteractive unattended-upgrades
# AWS CLI for scripts/backup-db.sh (database backups to Cloudflare R2). Ubuntu 24.04 ships it as a snap.
command -v aws >/dev/null 2>&1 || sudo snap install aws-cli --classic

echo "[setup] Installing Docker Engine and the Compose plugin from Docker's apt repository..."
if ! command -v docker >/dev/null 2>&1; then
  sudo install -m 0755 -d /etc/apt/keyrings
  sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  sudo chmod a+r /etc/apt/keyrings/docker.asc
  # shellcheck source=/dev/null
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "${VERSION_CODENAME}") stable" \
    | sudo tee /etc/apt/sources.list.d/docker.list >/dev/null
  sudo apt-get update -y
  sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi
sudo usermod -aG docker "${USER}"

echo "[setup] Docker log rotation..."
sudo tee /etc/docker/daemon.json >/dev/null <<'JSON'
{ "log-driver": "json-file", "log-opts": { "max-size": "10m", "max-file": "5" } }
JSON
sudo systemctl restart docker

echo "[setup] 4 GB swap file (helps the image builds on 12 GB)..."
if ! swapon --show | grep -q /swapfile; then
  sudo fallocate -l 4G /swapfile
  sudo chmod 600 /swapfile
  sudo mkswap /swapfile
  sudo swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
fi

echo "[setup] Firewall: allow 80 and 443 (Oracle's Ubuntu image only allows 22). Postgres, Redis and Grafana stay closed."
for port in 80 443; do
  if ! sudo iptables -C INPUT -p tcp --dport "${port}" -m state --state NEW -j ACCEPT 2>/dev/null; then
    # Insert above Oracle's catch-all REJECT rule if there is one, otherwise append.
    reject_line="$(sudo iptables -L INPUT --line-numbers -n | awk '$2 == "REJECT" {print $1; exit}')"
    if [[ -n "${reject_line}" ]]; then
      sudo iptables -I INPUT "${reject_line}" -p tcp --dport "${port}" -m state --state NEW -j ACCEPT
    else
      sudo iptables -A INPUT -p tcp --dport "${port}" -m state --state NEW -j ACCEPT
    fi
  fi
done
sudo netfilter-persistent save

echo "[setup] SSH: keys only..."
# A drop-in, because Ubuntu cloud images can set PasswordAuthentication in sshd_config.d and the first value wins.
sudo tee /etc/ssh/sshd_config.d/00-tailorfit.conf >/dev/null <<'SSHD'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
SSHD
sudo sshd -t
sudo systemctl reload ssh || sudo systemctl reload sshd

echo "[setup] Read-only deploy key for the private GitHub repo..."
if [[ ! -f "${DEPLOY_KEY}" ]]; then
  ssh-keygen -t ed25519 -N "" -C "tailorfit-staging-deploy" -f "${DEPLOY_KEY}"
fi
if ! grep -q "Host github.com" "${HOME}/.ssh/config" 2>/dev/null; then
  printf 'Host github.com\n  IdentityFile %s\n  IdentitiesOnly yes\n' "${DEPLOY_KEY}" >> "${HOME}/.ssh/config"
  chmod 600 "${HOME}/.ssh/config"
fi
ssh-keyscan -t ed25519 github.com >> "${HOME}/.ssh/known_hosts" 2>/dev/null

sudo mkdir -p "${APP_DIR}"
sudo chown "${USER}:${USER}" "${APP_DIR}"

if [[ ! -d "${APP_DIR}/.git" ]]; then
  if git ls-remote "${REPO_SSH}" >/dev/null 2>&1; then
    git clone "${REPO_SSH}" "${APP_DIR}"
  else
    echo
    echo "[setup] Add this key to GitHub: repo Settings > Deploy keys > Add deploy key (leave write access off):"
    echo
    cat "${DEPLOY_KEY}.pub"
    echo
    echo "[setup] Then run this script again to clone the repo."
    exit 0
  fi
fi

mkdir -p "${APP_DIR}/secrets"
chmod 700 "${APP_DIR}/secrets"
if [[ ! -f "${APP_DIR}/.env" ]]; then
  cp "${APP_DIR}/ops/deploy/staging.env.example" "${APP_DIR}/.env"
  chmod 600 "${APP_DIR}/.env"
  echo "[setup] Created ${APP_DIR}/.env from the staging example. Fill it in (nano ${APP_DIR}/.env), then run:"
  echo "        bash ${APP_DIR}/ops/deploy/deploy.sh"
fi

echo "[setup] Nightly database backup to R2 at 02:00 UTC (skips quietly until R2 is set in .env)..."
# cron's PATH lacks /snap/bin, where the aws-cli snap lives.
CRON_LINE="0 2 * * * PATH=/snap/bin:/usr/local/bin:/usr/bin:/bin; grep -qE '^R2_ACCOUNT_ID=\"?[^\" ]+' ${APP_DIR}/.env && bash ${APP_DIR}/scripts/backup-db.sh >> \${HOME}/tailorfit-backup.log 2>&1"
( crontab -l 2>/dev/null | grep -v 'scripts/backup-db.sh' ; echo "${CRON_LINE}" ) | crontab -

echo "[setup] Done. Sign out and back in once so the docker group applies."
