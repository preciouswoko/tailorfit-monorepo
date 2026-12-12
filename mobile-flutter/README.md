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
- **Android:** `INTERNET`, `ACCESS_COARSE_LOCATION`, `ACCESS_FINE_LOCATION`, `FOREGROUND_SERVICE`, and `FOREGROUND_SERVICE_LOCATION` permissions in the main manifest (release builds need `INTERNET`; rider online dispatch uses a foreground-service notification while sharing live location), debug-only cleartext rule in `android/app/src/debug/res/xml/network_security_config.xml`, and `<queries>` entries for `tel:`, `https:`, and `geo:` links. The camera plugin adds the `CAMERA` permission itself.
- **iOS:** minimum iOS 15.5 (required by Google ML Kit pose detection) in `ios/Podfile`
  and the Xcode project, `NSCameraUsageDescription`, `NSPhotoLibraryUsageDescription`, `NSLocationWhenInUseUsageDescription`, `NSLocationAlwaysAndWhenInUseUsageDescription`, and `UIBackgroundModes` (`location`) in `ios/Runner/Info.plist` so riders can keep sharing live location while navigating during active trips.

### CI
- `.github/workflows/ci.yml` (Linux): analyze, tests and a debug APK build.
- `.github/workflows/ios.yml` (macOS): `flutter build ios --release --no-codesign`, only when
  `mobile-flutter/` or that workflow changes. It needs no Firebase file and no Apple account.

### Still needed before a store release
- Firebase config files for push notifications: `android/app/google-services.json` and
  `ios/Runner/GoogleService-Info.plist` (the app starts without them, with push turned off).
- A release signing config for Android (it signs with the debug key for now) and an
  Apple team and bundle id in Xcode.

### Supported platforms
Android and iOS only. Quick Scan depends on the camera and Google ML Kit, which have
no macOS, Windows, Linux or web support, so those platforms are not set up.
