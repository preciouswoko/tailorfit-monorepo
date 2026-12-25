# TailorFit Mobile (Flutter)

The `android/` and `ios/` folders are committed and already configured, so you
do not need to run `flutter create .`.

First-time setup on your machine (Flutter 3.44.9, the version CI uses):
```bash
flutter pub get
flutter run \
  --dart-define=API_BASE_URL=https://<your-api-host> \
  --dart-define=GOOGLE_MAPS_API_KEY=<your-maps-key> \
  --dart-define=PAYMENT_CALLBACK_URL=https://<your-callback-url>
```
Without `API_BASE_URL`, debug builds call `http://10.0.2.2` on the Android
emulator and `http://localhost` elsewhere. Plain HTTP is allowed only in Android
debug builds, for those two hosts.

### Maps and Paystack `--dart-define` configuration
- **`GOOGLE_MAPS_API_KEY` (optional):**
  - **Android:** `android/app/build.gradle.kts` decodes `dart-defines` and injects the key into the `com.google.android.geo.API_KEY` manifest placeholder.
  - **iOS:** `MapPinView` forwards `GOOGLE_MAPS_API_KEY` to `ios/Runner/AppDelegate.swift` over the `tailorfit/maps` method channel (calling `GMSServices.provideAPIKey`) before mounting `GoogleMap`, and only renders the map when native iOS confirms the key is configured (an optional `GMSApiKey` Info.plist build setting is also supported).
  - If no key is provided, checkout map pin fields fall back to "Use my current location" and manual coordinates. Only coordinates are sent to the maps provider.
- **`PAYMENT_CALLBACK_URL` (optional):** should match the backend's Paystack callback URL so the in-app Paystack WebView closes as soon as Paystack redirects there and hands off to `GET /api/payments/{reference}` verification polling.

### Platform setup already in the repo
- **Android:** `INTERNET`, `ACCESS_COARSE_LOCATION`, `ACCESS_FINE_LOCATION`, `FOREGROUND_SERVICE`, and `FOREGROUND_SERVICE_LOCATION` permissions in the main manifest (release builds need `INTERNET`; rider online dispatch uses a foreground-service notification while sharing live location), `android:allowBackup="false"`, release `android/app/src/main/res/xml/network_security_config.xml` (HTTPS only, system CAs only — blocking cleartext traffic and user-installed proxy CAs), debug-only cleartext override in `android/app/src/debug/res/xml/network_security_config.xml` for `10.0.2.2` and `localhost`, R8 code/resource shrinking with `proguard-rules.pro`, and `<queries>` entries for `tel:`, `https:`, and `geo:` links. The camera plugin adds the `CAMERA` permission itself.
- **iOS:** minimum iOS 15.5 (required by Google ML Kit pose detection) in `ios/Podfile`
  and the Xcode project, `NSCameraUsageDescription`, `NSPhotoLibraryUsageDescription`, `NSLocationWhenInUseUsageDescription`, `NSLocationAlwaysAndWhenInUseUsageDescription`, and `UIBackgroundModes` (`location`) in `ios/Runner/Info.plist` so riders can keep sharing live location while navigating during active trips.

### Release security & store builds
- **HTTPS enforced in release mode:** `AppConfig` rejects missing or non-`https://` `API_BASE_URL` (and non-`https://` `PAYMENT_CALLBACK_URL`) at startup in `kReleaseMode`.
- **Optional TLS certificate pinning:** pass comma-separated SHA-256 DER fingerprints (primary + backup pin) of the API server's own certificate, not its issuer's, via `--dart-define=API_CERT_SHA256_PINS=<pin1>,<pin2>`. Read one with `openssl s_client -connect <host>:443 -servername <host> </dev/null | openssl x509 -outform der | sha256sum`.
  **Leave it unset while the host renews certificates by itself** (Render, Cloudflare and Let's Encrypt do, every few weeks to months): each renewal changes the fingerprint and locks out every installed app until it is updated. Pin only a certificate you renew yourself, and ship the next certificate's pin before switching. It covers the app's API calls, not the live-updates (SignalR) connection.
- **Dart obfuscation:** always build store artifacts with `--obfuscate --split-debug-info=build/symbols` and archive the symbol files outside the repo for crash symbolication:
  ```bash
  TAILORFIT_REQUIRE_RELEASE_SIGNING=true flutter build appbundle --release \
    --obfuscate --split-debug-info=build/symbols \
    --dart-define=API_BASE_URL=https://<your-api-host> \
    --dart-define=GOOGLE_MAPS_API_KEY=<android-restricted-maps-key> \
    --dart-define=PAYMENT_CALLBACK_URL=https://<your-callback-url>
  ```
- **Android release signing:** supply either a git-ignored `android/key.properties` (`storeFile`, `storePassword`, `keyAlias`, `keyPassword`) or the `TAILORFIT_KEYSTORE_PATH`, `TAILORFIT_KEYSTORE_PASSWORD`, `TAILORFIT_KEY_ALIAS`, and `TAILORFIT_KEY_PASSWORD` environment variables. Set `TAILORFIT_REQUIRE_RELEASE_SIGNING=true` in release CI so a build never falls back to debug signing.
- **Google Maps API key restrictions:** create separate Google Cloud API keys for Android (restricted to package `com.tailorfit.tailorfit_mobile` + release SHA-1 fingerprint) and iOS (restricted to your bundle ID), scoped strictly to Maps SDK for Android/iOS. Never reuse the backend Routes API key in the mobile app.

### CI
- `.github/workflows/ci.yml` (Linux): analyze, tests and a debug APK build.
- `.github/workflows/mobile-staging-apk.yml` (manual): signed release APK pointed at staging, sent to testers through Firebase App Distribution and attached to the run. Secrets: `ops/deploy/free-tier-setup-guide.md`, step 10.
- `.github/workflows/ios.yml` (macOS): `flutter build ios --release --no-codesign`, only when
  `mobile-flutter/` or that workflow changes. It needs no Firebase file and no Apple account.

### Still needed before a store release
- Firebase config files for push notifications: `android/app/google-services.json` and
  `ios/Runner/GoogleService-Info.plist` (git-ignored; the app starts without them, with push turned off).
- Your production Android upload keystore (via `android/key.properties` or `TAILORFIT_KEYSTORE_*` env vars) and Apple signing team in Xcode.

### Supported platforms
Android and iOS only. Quick Scan depends on the camera and Google ML Kit, which have
no macOS, Windows, Linux or web support, so those platforms are not set up.
