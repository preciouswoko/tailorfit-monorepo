#!/usr/bin/env bash
set -euo pipefail

echo "[sync-api] Validating contracts/openapi.yaml..."
if command -v npx >/dev/null 2>&1; then
  npx --yes @redocly/cli lint contracts/openapi.yaml || true
  echo "[sync-api] Generating TypeScript types for web-react..."
  npx --yes openapi-typescript contracts/openapi.yaml -o web-react/src/api-types.d.ts
else
  echo "Install Node.js/npx to regenerate TypeScript API types."
fi
