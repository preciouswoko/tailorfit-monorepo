# TailorFit free staging and Android testing: setup guide

This guide sets up a staging copy of TailorFit that testers can use on Android phones, for ₦0 a month. Follow the steps in order. Most of them work from a phone browser. Steps marked **Terminal** happen in a terminal on the server; Oracle's Cloud Shell gives you one in the browser, so you don't need a computer for those either, though a bigger screen helps.

What you end up with:

- The API, database, Redis, body-scan worker and monitoring on one free Oracle Cloud server, at an address like `https://tailorfit-api.duckdns.org`.
- The admin portal on Cloudflare Pages, at an address like `https://tailorfit-admin.pages.dev`.
- A signed Android app pointed at staging, sent to testers by Firebase App Distribution.
- Push notifications, crash reports, test payments with Paystack and email, all on free plans.

Limits checked on 20 December 2026. Free plans change, so look at each site's pricing page when you sign up.

## Before you start

- **One Gmail address for TailorFit**, for example `tailorfit.staging@gmail.com`, so every account belongs to the business, not to you personally. Turn on 2-Step Verification on it (Google Account > Security). Step 8 needs that.
- **A password manager** (Google Password Manager is fine). You'll create about 15 passwords and keys. Write down where each one is stored.
- **A Visa or Mastercard that works for international online payments.** Oracle and Cloudflare use it to check who you are. Neither charges it on the free plans. Oracle may place a small temporary hold that is released.
- About two hours, in one sitting or spread over a few days.

## The accounts

| # | Platform | What it's for | Card? |
|---|---|---|---|
| 1 | GitHub | Fix the billing block so the automatic checks run again | No |
| 2 | Oracle Cloud | The free server | Yes, to verify |
| 3 | DuckDNS | Free web address for the server | No |
| 4 | Server setup | Install Docker and the app on the server | No |
| 5 | Cloudflare | R2 file storage and Pages for the admin portal | Yes, for R2 |
| 6 | Firebase | Push notifications, crash reports, sending the app to testers | No |
| 7 | Paystack | Payments in test mode | No |
| 8 | Gmail app password | Sign-in codes and password reset emails | No |
| 9 | Android signing key | So testers can install updates over the old app | No |
| 10 | GitHub secrets | Lets GitHub deploy the server and build the app | No |
| 11 | First deploy | Start everything | No |
| 12 | Testers | Build the app and invite testers | No |

---

## 1. GitHub: unblock the free minutes

The automatic checks (CI) fail at the moment because GitHub billing is blocked, usually because a card on the account failed or there is an unpaid balance. A private repo on the free plan includes about 2,000 Linux minutes a month, which is plenty.

1. Open [github.com/settings/billing](https://github.com/settings/billing) (signed in as `preciouswoko`).
2. If there is an amount due, either pay it or open **Payment information** and remove the failed card. With no card on file, GitHub uses only the free minutes and stops there, so it can never charge you.
3. Under **Budgets and alerts**, check that any Actions budget is $0 with "stop usage" on, so nothing beyond the free minutes is ever billed.
4. **Save minutes by pausing the iOS check.** macOS minutes cost about 10 times as much as Linux ones, so one iOS build uses around 150 of the 2,000. In the repo, open **Actions > iOS build > ⋯ > Disable workflow**. Turn it back on when iOS testing starts.
5. Open the repo's **Actions** tab, open the latest failed "TailorFit CI" run and tap **Re-run all jobs**. It should go green.

## 2. Oracle Cloud: the free server

1. Go to [oracle.com/cloud/free](https://www.oracle.com/cloud/free/) and tap **Start for free**. Use the TailorFit Gmail.
2. **Home region:** pick **UK South (London)**. You can't change it later, and the free server can only live there. Traffic from Nigeria usually goes through Europe, so London is often faster than Johannesburg.
3. Enter the card to verify. Choose the free account; **don't upgrade** to Pay As You Go for now.
4. When the console opens, go to **☰ > Compute > Instances > Create instance**:
   - **Name:** `tailorfit-staging`
   - **Image:** tap **Change image > Ubuntu > Canonical Ubuntu 24.04** (the `aarch64` one).
   - **Shape:** **Change shape > Ampere > VM.Standard.A1.Flex**, **2 OCPUs** and **12 GB** memory. That is the whole free allowance; more would be billed.
   - **Networking:** let it create a new virtual cloud network and public subnet, and keep **Assign a public IPv4 address** on.
   - **SSH keys:** **Generate a key pair for me**, then tap **Save private key**. Keep this file safe (Google Drive or the password manager). Without it you can't get into the server.
   - **Boot volume:** tick **Specify a custom boot volume size** and enter **100 GB** (free up to 200 GB).
   - Tap **Create**. If it says **Out of capacity**, try another availability domain on the same page, or try again in a few hours. This is common and goes away.
5. When it shows **Running**, copy the **Public IP address** (for example `141.147.10.20`).
6. **Open the web ports.** On the instance page, tap the subnet link, then the **Default Security List**, then **Add Ingress Rules**. Add two rules, both with source CIDR `0.0.0.0/0` and protocol TCP: destination port **80**, and destination port **443**.
7. **Budget alert, for peace of mind:** **☰ > Billing & Cost Management > Budgets > Create budget**, amount **1** (USD), alert at 1% to the TailorFit Gmail. You'll get an email if anything ever costs money.

Oracle can reclaim a free server that sits idle (CPU, network and memory all under 20%) for 7 days. TailorFit's containers normally keep memory above that, but if Oracle emails you about an idle instance, reply in this project and we'll deal with it.

## 3. DuckDNS: a free web address

1. Go to [duckdns.org](https://www.duckdns.org) and sign in with the TailorFit Gmail (Google) or GitHub.
2. Under **domains**, type `tailorfit-api` (or another name if it's taken) and tap **add domain**.
3. In **current ip**, paste the Oracle public IP and tap **update ip**.
4. Your API address is now `https://tailorfit-api.duckdns.org`. Use your own name everywhere this guide says `tailorfit-api`.
5. Copy the **token** at the top of the page into the password manager. You only need it if the server's IP ever changes.

## 4. Set up the server (Terminal)

This installs Docker, closes everything except the web ports, and downloads the app. Do this after the pull request that adds this guide is merged.

1. In the Oracle console, tap the **Cloud Shell** icon (`>_`, top right). A terminal opens at the bottom of the page.
2. Upload the private key from step 2: in Cloud Shell's **⚙ menu > Upload**, pick the key file. Then connect (replace the IP and file name):
   ```bash
   chmod 600 ssh-key-*.key
   ssh -i ssh-key-*.key ubuntu@141.147.10.20
   ```
   Type `yes` the first time. The prompt changes to `ubuntu@tailorfit-staging`.
3. Make a read-only key for the private GitHub repo and show it:
   ```bash
   ssh-keygen -t ed25519 -N "" -C tailorfit-staging-deploy -f ~/.ssh/tailorfit_deploy
   cat ~/.ssh/tailorfit_deploy.pub
   ```
4. Copy the line it prints (it starts with `ssh-ed25519`). On GitHub, open the repo's **Settings > Deploy keys > Add deploy key**, title `staging server`, paste it, leave **Allow write access** off, and save.
5. Back in the terminal, download the repo and run the setup script:
   ```bash
   GIT_SSH_COMMAND="ssh -i ~/.ssh/tailorfit_deploy -o StrictHostKeyChecking=accept-new" \
     git clone git@github.com:preciouswoko/tailorfit-monorepo.git /tmp/tailorfit
   bash /tmp/tailorfit/ops/deploy/server-setup.sh
   ```
   It takes about 10 minutes. At the end it says it created `/opt/tailorfit/.env`.
6. Type `exit` and connect again (step 2's `ssh` line) so Docker works without `sudo`.

Leave the terminal open: steps 9 and 11 use it again.

## 5. Cloudflare: file storage and the admin portal

Sign up at [dash.cloudflare.com/sign-up](https://dash.cloudflare.com/sign-up) with the TailorFit Gmail.

**R2 storage (photos, KYC documents, backups). Free up to 10 GB.**

1. **Storage & databases > R2 > Overview**, then add the R2 subscription. It asks for the card but the free allowance costs nothing.
2. **Create bucket**, name `tailorfit-staging`, location **Automatic**. Leave public access off.
3. In the bucket, **Settings > CORS policy > Add CORS policy**, and paste this (change the address to your Pages address from below once you have it):
   ```json
   [{"AllowedOrigins":["https://tailorfit-admin.pages.dev"],"AllowedMethods":["GET","PUT"],"AllowedHeaders":["*"],"MaxAgeSeconds":3600}]
   ```
4. Back on **R2 > Overview**, tap **Manage API tokens > Create API token**. Permission **Object Read & Write**, apply to **tailorfit-staging** only. Save the **Access Key ID**, **Secret Access Key** and your **Account ID** (shown on the R2 overview page). The secret is shown once.

**Pages (the admin portal).**

1. **Workers & Pages > Create > Pages > Connect to Git.** Authorise GitHub for the `tailorfit-monorepo` repo only.
2. Project name `tailorfit-admin`, production branch `main`.
3. Build settings: framework preset **None**, build command `npm run build`, build output directory `dist`, root directory `web-react`.
4. Environment variables: `VITE_API_BASE_URL` = `https://tailorfit-api.duckdns.org`, and `NODE_VERSION` = `24`.
5. **Save and Deploy.** When it finishes, your portal is at `https://tailorfit-admin.pages.dev` (or the name Cloudflare gives you). Pages builds don't use GitHub minutes, and every push to `main` redeploys it.

## 6. Firebase: push, crash reports and sending the app

1. Go to [console.firebase.google.com](https://console.firebase.google.com) with the TailorFit Gmail and **Create a project** named `tailorfit-staging`. Google Analytics is optional; you can turn it off. It stays on the free Spark plan.
2. **Add app > Android.** Package name `com.tailorfit.tailorfit_mobile` (exactly this; it's what the app uses today). Download **google-services.json** and keep it.
3. **Build > Crashlytics > Get started** (crash reports). Cloud Messaging (push) is on already.
4. **API key for push from the server:** **⚙ Project settings > Service accounts > Generate new private key.** Save the file as `firebase-adminsdk.json`.
5. **Your app ID:** **⚙ Project settings > General**, under your Android app, copy **App ID** (looks like `1:123456789:android:abc123`).
6. **App Distribution:** **Release & Monitor > App Distribution > Get started.** Open **Testers & Groups**, **Add group** named `testers` (its alias must be `testers`), and add your testers' email addresses.
7. **A key for GitHub to upload builds:** open [console.cloud.google.com/iam-admin/serviceaccounts](https://console.cloud.google.com/iam-admin/serviceaccounts), pick the `tailorfit-staging` project, **Create service account** named `github-app-distribution`, give it the role **Firebase App Distribution Admin**, then **Keys > Add key > JSON**. Save the file.

## 7. Paystack: test payments

1. Sign up at [paystack.com](https://paystack.com) (Create a free account). You don't need to finish business verification for test mode.
2. Keep the dashboard in **Test mode**. Open **Settings > API Keys & Webhooks**.
3. Copy the **Test Secret Key** (`sk_test_...`).
4. Set **Test Webhook URL** to `https://tailorfit-api.duckdns.org/api/payments/paystack/webhook` and save.
5. Testers pay with Paystack's test cards (listed in Paystack's docs under test payments). No real money moves.

## 8. Gmail: send sign-in codes and reset emails

Resend, the email service the app uses in production, needs a domain you own. Until you buy one, staging sends from the TailorFit Gmail, which allows roughly 500 emails a day.

1. Open [myaccount.google.com/apppasswords](https://myaccount.google.com/apppasswords) on the TailorFit Gmail (2-Step Verification must be on).
2. Create an app password named `TailorFit staging`. Copy the 16 letters it shows; that's the `SMTP_PASSWORD`.

## 9. Android signing key (Terminal)

Every build must be signed with the same key, or testers have to uninstall before each update. This key will also be your Play Store upload key later, so back it up in two places.

On the server terminal:
```bash
keytool -genkeypair -v -keystore ~/tailorfit-upload.jks -keyalg RSA -keysize 2048 -validity 10000 -alias upload
```
It asks for a password (save it as the keystore password) and for your name and company; press Enter to use the same password for the key. Then:
```bash
base64 -w0 ~/tailorfit-upload.jks; echo
```
Copy the long line it prints. That's `ANDROID_KEYSTORE_BASE64` in step 10. Also download the file for backup: in Cloud Shell, first run `scp -i ssh-key-*.key ubuntu@141.147.10.20:tailorfit-upload.jks .` (in a new Cloud Shell tab, not on the server), then **⚙ > Download** `tailorfit-upload.jks` and put it in Google Drive.

When the key is safely in Google Drive and in GitHub (step 10), delete it from the server so a server break-in can't steal it:
```bash
shred -u ~/tailorfit-upload.jks
```

## 10. GitHub secrets and variables

These let GitHub deploy to the server after every merge and build the Android app.

**A key for GitHub to reach the server (Terminal):**
```bash
ssh-keygen -t ed25519 -N "" -C github-actions -f ~/.ssh/github_actions
cat ~/.ssh/github_actions.pub >> ~/.ssh/authorized_keys
cat ~/.ssh/github_actions
```
Copy everything it prints, including the `BEGIN` and `END` lines. Once it's saved as the `STAGING_SSH_KEY` secret below, delete the private key from the server (the server only needs the public half, which is now in `authorized_keys`):
```bash
rm -f ~/.ssh/github_actions
```

In the repo on GitHub: **Settings > Secrets and variables > Actions**.

On the **Secrets** tab, tap **New repository secret** for each:

| Name | Value |
|---|---|
| `STAGING_SSH_HOST` | The Oracle public IP |
| `STAGING_SSH_USER` | `ubuntu` |
| `STAGING_SSH_KEY` | The `github_actions` private key from just above |
| `ANDROID_KEYSTORE_BASE64` | The long line from step 9 |
| `ANDROID_KEYSTORE_PASSWORD` | The keystore password from step 9 |
| `ANDROID_KEY_ALIAS` | `upload` |
| `STAGING_GOOGLE_SERVICES_JSON` | The whole content of `google-services.json` from step 6 |
| `FIREBASE_APP_DISTRIBUTION_SA_JSON` | The whole content of the GitHub service account JSON from step 6.7 |

On the **Variables** tab, tap **New repository variable** for each:

| Name | Value |
|---|---|
| `STAGING_API_BASE_URL` | `https://tailorfit-api.duckdns.org` |
| `FIREBASE_ANDROID_APP_ID` | The App ID from step 6.5 |

(GitHub's "environments" would be tidier, but they need a paid plan on private repos.)

## 11. First deploy (Terminal)

1. Open the settings file on the server:
   ```bash
   nano /opt/tailorfit/.env
   ```
   Replace every `CHANGE_ME` with the values from the steps above. For the random secrets, run `openssl rand -hex 32` in another terminal tab and paste the result. Save with **Ctrl+O**, **Enter**, then **Ctrl+X**. The deploy refuses to start while any `CHANGE_ME` is left.
2. Put the Firebase server key in place. Upload `firebase-adminsdk.json` to Cloud Shell (**⚙ > Upload**), then from a Cloud Shell tab (not the server):
   ```bash
   scp -i ssh-key-*.key firebase-adminsdk.json ubuntu@141.147.10.20:/opt/tailorfit/secrets/
   ```
3. Start everything:
   ```bash
   bash /opt/tailorfit/ops/deploy/deploy.sh
   ```
   The first build takes about 15 to 20 minutes on the free server. It ends with `Healthy at https://tailorfit-api.duckdns.org/health`.
4. Open `https://tailorfit-api.duckdns.org/health` on your phone. It should say healthy.
5. Open the admin portal (`https://tailorfit-admin.pages.dev`) and sign in with `BOOTSTRAP_ADMIN_EMAIL` and `BOOTSTRAP_ADMIN_PASSWORD`. Change the password, then empty those two lines in `.env` and run the deploy again.

From now on, every merge to `main` that passes CI deploys to the server by itself (the **Deploy staging** workflow). If the new version doesn't answer its health check, it goes back to the previous one.

## 12. Build the app and invite testers

1. In the repo, open **Actions > Android staging APK > Run workflow**. Write what testers should try in **release notes** and tap **Run workflow**. It takes about 15 minutes.
2. Testers in the `testers` group get an email from Firebase. They tap the link on their Android phone, allow installs from that source when Android asks, and install TailorFit. Later builds show up as updates.
3. To share without Firebase (for example over WhatsApp), open the finished run, download the `tailorfit-staging-NN` file under **Artifacts**, unzip it and send the `.apk`.

What testers can do on staging: sign up, measure (manual and photo scan), browse, order and pay with test cards, follow orders, and use the tailor and rider modes. What they can't: rider delivery pricing and map pins need Google Maps, which needs a Google Cloud billing account, so customers choose self-pickup for now. AI design images are off; fabric photos get catalogue matches.

## Plan B: if Oracle refuses your card or has no free capacity

Use these instead of steps 2 to 4 and 11. Cloudflare, Firebase, Paystack, Gmail and the Android steps stay the same.

| Service | Sign up | What to set |
|---|---|---|
| **Neon** (Postgres, 1 GB free) | [neon.com](https://neon.com) | Create project `tailorfit-staging` in a Europe region. Copy the connection details. |
| **Upstash** (Redis, 256 MB and 500,000 commands a month free) | [upstash.com](https://upstash.com) | Create a Redis database in Europe. Copy the endpoint and password. |
| **Modal** (scan worker, $30 of free credit a month) | [modal.com](https://modal.com) | From a computer: `pip install modal`, `modal setup`, create secret `tailorfit-secrets` with `MODAL_API_TOKEN`, `MODAL_WEBHOOK_HMAC_SECRET` and `ALLOWED_CALLBACK_ORIGIN=https://tailorfit-api.onrender.com`, then `modal deploy services-python/modal_body_scan.py`. Copy the `process_scan` URL. |
| **Render** (API, free) | [render.com](https://render.com) | **New > Web Service** from the repo, root directory `backend-dotnet`, runtime **Docker**, instance type **Free**. Add the variables below. |

Render variables: everything in `ops/deploy/staging.env.example` except `APP_DOMAIN`, `ADMIN_DOMAIN` and `POSTGRES_*`. Keep the `SMTP_*` lines; email uses the same settings on Render. If the API logs show `SMTP email delivery failed`, the host is blocking SMTP: use Resend, or set `SIGN_IN_ALLOW_WHEN_CODE_EMAIL_FAILS` = `true` so testers can sign in on new devices without the emailed code (staging only). Then add:

- `PORT` = `8080`
- `ConnectionStrings__DefaultConnection` = `Host=<neon host>;Database=<db>;Username=<user>;Password=<password>;SSL Mode=Require`
- `REDIS_URL` = `<upstash endpoint>:6379,password=<password>,ssl=True,abortConnect=False`
- `API_PUBLIC_URL` = `https://tailorfit-api.onrender.com` (your Render address)
- `MODAL_SCAN_ENDPOINT` = the Modal `process_scan` URL
- `FIREBASE_CREDENTIALS_PATH` = `/etc/secrets/firebase-adminsdk.json`, and add `firebase-adminsdk.json` as a Render **Secret File**
- `PASSWORD_RESET_URL` = `https://tailorfit-admin.pages.dev/password-reset` (your Pages address). Plan B has no helper page for reset links: opening one shows the admin sign-in. Testers copy the token after `token=` from the link text in the email instead, and paste it into the app under **Forgot password > I Already Have a Reset Token**.

Then use the Render address instead of the DuckDNS one in Cloudflare Pages, Paystack and the GitHub variable `STAGING_API_BASE_URL`, and skip the `STAGING_SSH_*` secrets (Render deploys on every push by itself).

Plan B's catches: the Render API sleeps after 15 minutes without visitors and takes about a minute to wake, so the first tap after a quiet spell is slow; background jobs (dispatch offers, payouts, reminders) pause while it sleeps; and Neon pauses the database after 5 minutes idle.

## What costs money later (not now)

- Google Play Console, one-time $25, when you open testing beyond your own testers or publish.
- Apple Developer Program, $99 a year, for TestFlight and the App Store.
- A domain (for example `tailorfit.ng` or `.app`), yearly. It lets email come from TailorFit through Resend and replaces the DuckDNS address.
- Google Maps Platform, for delivery pricing and map pins. It needs a billing account with a card; usage within Google's free monthly caps costs nothing.
- Paid hosting for production, before real customers and real money.

## Where things are

- How the server works, deploys, rollbacks, backups and logs: `ops/deploy/README.md`.
- Why these services: `docs/adr/0004-hosting.md`.
- Every server setting: `ops/deploy/staging.env.example`.
