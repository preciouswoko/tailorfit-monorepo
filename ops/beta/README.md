# Closed-beta test data

`load-test-data.mjs` fills a **staging** API with accounts to test on real phones:

- 3 verified tailors with 3 published designs each. Their names end in "(Test)".
- 1 verified rider with guarantors, able to go online.
- 1 customer with measurements for an adult and a child.

It calls the public API like the apps do, so the normal rules, audit log and notifications apply. Never run it against
production. (`SEED_DEV_DATA` is different: it adds bare logins on a developer's machine and refuses to run anywhere else.)

## Run it from GitHub

Add these under **Settings > Secrets and variables > Actions**, then use **Actions > Load beta test data > Run workflow**.

| Name | Kind | Value |
|---|---|---|
| `STAGING_API_BASE_URL` | Variable | The staging API address (already set for the Android build) |
| `STAGING_ADMIN_EMAIL`, `STAGING_ADMIN_PASSWORD` | Secrets | A staging admin who can review users and compliance |
| `BETA_TEST_EMAIL` | Secret | An inbox you can open, without a "+". `ada@gmail.com` gives `ada+tf-tailor1@gmail.com` and so on, so every sign-in code reaches it |
| `BETA_TEST_PASSWORD` | Secret | One password for all test accounts, 12 characters or more |

Pick a latitude and longitude near where you'll test: riders are only offered trips that start within 15 km of them. The
place is used when the accounts are first created; running again doesn't move them.

**load** can be run again at any time and adds only what is missing. **hide** rejects the test tailors and rider, so
customers no longer see them; run it before real customers order. **load** brings them back.

The API allows 10 sign-ins a minute, so a second run may pause for a minute.

## Run it from a computer

```bash
API_BASE_URL=... ADMIN_EMAIL=... ADMIN_PASSWORD=... TEST_EMAIL=... TEST_PASSWORD=... node ops/beta/load-test-data.mjs
```

The API needs working photo storage (R2). `images/` holds drawings made for this purpose, not photos of real people or IDs.
