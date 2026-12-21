#!/usr/bin/env node
// Uploads a signed Android APK to Firebase App Distribution using the official
// Firebase App Distribution REST v1 API and a Google Cloud service account JSON.
// Zero external dependencies (Node 20+ built-in crypto & fetch).

import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';

const appId = process.env.FIREBASE_ANDROID_APP_ID?.trim();
const saRaw = process.env.FIREBASE_SERVICE_ACCOUNT_JSON?.trim();
const apkPath = process.argv[2];
const groups = (process.env.TESTERS_GROUP || 'testers')
  .split(',')
  .map((s) => s.trim())
  .filter(Boolean);
const releaseNotes = (process.env.RELEASE_NOTES || 'New staging build').trim();

if (!appId || !saRaw || !apkPath) {
  console.error('Usage: FIREBASE_ANDROID_APP_ID=... FIREBASE_SERVICE_ACCOUNT_JSON=... node upload-firebase-apk.mjs <apkPath>');
  process.exit(1);
}

// Parse project number from appId (format: 1:<projectNumber>:android:<hash>)
const appParts = appId.split(':');
if (appParts.length < 4 || !/^\d+$/.test(appParts[1])) {
  console.error(`Invalid FIREBASE_ANDROID_APP_ID format: ${appId}`);
  process.exit(1);
}
const projectNumber = appParts[1];

let sa;
try {
  sa = JSON.parse(saRaw.replace(/^\uFEFF/, ''));
} catch (err) {
  console.error('FIREBASE_SERVICE_ACCOUNT_JSON is not valid JSON:', err.message);
  process.exit(1);
}

async function getAccessToken() {
  const now = Math.floor(Date.now() / 1000);
  const b64u = (obj) => Buffer.from(JSON.stringify(obj)).toString('base64url');
  const header = b64u({ alg: 'RS256', typ: 'JWT', kid: sa.private_key_id });
  const claim = b64u({
    iss: sa.client_email,
    scope: 'https://www.googleapis.com/auth/cloud-platform',
    aud: sa.token_uri || 'https://oauth2.googleapis.com/token',
    iat: now,
    exp: now + 3600,
  });
  const unsigned = `${header}.${claim}`;
  const sig = crypto.createSign('RSA-SHA256').update(unsigned).sign(sa.private_key, 'base64url');

  const res = await fetch(sa.token_uri || 'https://oauth2.googleapis.com/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer',
      assertion: `${unsigned}.${sig}`,
    }),
  });
  const body = await res.json();
  if (!res.ok || !body.access_token) {
    throw new Error(`OAuth token exchange failed (${res.status}): ${JSON.stringify(body)}`);
  }
  return body.access_token;
}

async function main() {
  const token = await getAccessToken();
  const fileBytes = fs.readFileSync(apkPath);
  const fileName = path.basename(apkPath);
  console.log(`Uploading ${fileName} (${(fileBytes.length / (1024 * 1024)).toFixed(1)} MB) to Firebase App Distribution...`);

  const uploadUrl = `https://firebaseappdistribution.googleapis.com/upload/v1/projects/${projectNumber}/apps/${encodeURIComponent(appId)}/releases:upload`;
  const uploadRes = await fetch(uploadUrl, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${token}`,
      'Content-Type': 'application/octet-stream',
      'X-Goog-Upload-Protocol': 'raw',
      'X-Goog-Upload-File-Name': fileName,
    },
    body: fileBytes,
  });
  const op = await uploadRes.json();
  if (!uploadRes.ok || !op.name) {
    throw new Error(`APK upload failed (${uploadRes.status}): ${JSON.stringify(op)}`);
  }

  // Poll the long-running upload operation until Firebase finishes processing the APK
  let finalOp = op;
  for (let i = 0; i < 60 && !finalOp.done; i++) {
    await new Promise((r) => setTimeout(r, 3000));
    const pollRes = await fetch(`https://firebaseappdistribution.googleapis.com/v1/${finalOp.name}`, {
      headers: { Authorization: `Bearer ${token}` },
    });
    finalOp = await pollRes.json();
    if (!pollRes.ok) {
      throw new Error(`Operation poll failed (${pollRes.status}): ${JSON.stringify(finalOp)}`);
    }
  }
  if (!finalOp.done || finalOp.error) {
    throw new Error(`Release processing failed: ${JSON.stringify(finalOp.error || finalOp)}`);
  }

  const release = finalOp.response?.release;
  if (!release?.name) {
    throw new Error(`Unexpected upload response: ${JSON.stringify(finalOp)}`);
  }
  console.log(`Uploaded release: ${release.displayVersion} (${release.buildVersion}) — ${release.firebaseConsoleUri || release.name}`);

  // Set release notes
  if (releaseNotes) {
    const patchRes = await fetch(
      `https://firebaseappdistribution.googleapis.com/v1/${release.name}?updateMask=releaseNotes.text`,
      {
        method: 'PATCH',
        headers: {
          Authorization: `Bearer ${token}`,
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({ releaseNotes: { text: releaseNotes } }),
      }
    );
    if (!patchRes.ok) {
      console.warn(`Warning: could not set release notes (${patchRes.status}): ${await patchRes.text()}`);
    }
  }

  // Distribute to tester groups
  if (groups.length > 0) {
    const distRes = await fetch(
      `https://firebaseappdistribution.googleapis.com/v1/${release.name}:distribute`,
      {
        method: 'POST',
        headers: {
          Authorization: `Bearer ${token}`,
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({ groupAliases: groups }),
      }
    );
    const distBody = await distRes.text();
    if (!distRes.ok) {
      throw new Error(`Distribution to groups [${groups.join(', ')}] failed (${distRes.status}): ${distBody}`);
    }
    console.log(`Distributed to Firebase App Distribution group(s): ${groups.join(', ')}`);
  }
}

main().catch((err) => {
  console.error(err.message || err);
  process.exit(1);
});
