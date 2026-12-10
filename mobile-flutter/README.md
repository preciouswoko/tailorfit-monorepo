# TailorFit Mobile (Flutter)

The `android/` and `ios/` folders are committed and already configured, so you
do not need to run `flutter create .`.

First-time setup on your machine (Flutter 3.44.9, the version CI uses):
```bash
flutter pub get
flutter run --dart-define=API_BASE_URL=https://<your-api-host>
```
Without `API_BASE_URL`, debug builds call `http://10.0.2.2` on the Android
emulator and `http://localhost` elsewhere. Plain HTTP is allowed only in Android
debug builds, for those two hosts.

### Platform setup already in the repo
- **Android:** `INTERNET` permission in the main manifest (release builds need it),
  debug-only cleartext rule in `android/app/src/debug/res/xml/network_security_config.xml`.
  The camera plugin adds the `CAMERA` permission itself.
- **iOS:** minimum iOS 15.5 (required by Google ML Kit pose detection) in `ios/Podfile`
  and the Xcode project, and `NSCameraUsageDescription` in `ios/Runner/Info.plist`.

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
