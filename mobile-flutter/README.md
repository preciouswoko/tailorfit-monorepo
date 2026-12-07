# TailorFit Mobile (Flutter)

First-time setup on your machine:
```bash
flutter create .
flutter pub get
flutter run
```
(`flutter create .` generates the `android/` and `ios/` native folders without overwriting `lib/`.)

### Camera permission for Quick Scan (iOS)
After running `flutter create .`, add `NSCameraUsageDescription` to `ios/Runner/Info.plist` before testing Quick Scan on an iOS device or simulator:
```xml
<key>NSCameraUsageDescription</key>
<string>TailorFit uses the camera to capture front and side photos for Quick Scan measurement estimates. Photos are deleted from your device immediately after upload.</string>
```
