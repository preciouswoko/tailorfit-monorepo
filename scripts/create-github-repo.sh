#!/usr/bin/env bash
set -euo pipefail

REPO_NAME="${1:-tailorfit-monorepo}"
VISIBILITY="${2:-private}"

git init
git add .
git commit -m "chore: initial TailorFit monorepo scaffold"
gh repo create "${REPO_NAME}" --"${VISIBILITY}" --source=. --remote=origin --push
echo "Repository created and pushed: ${REPO_NAME}"
