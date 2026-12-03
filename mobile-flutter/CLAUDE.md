# mobile-flutter (Customer, Tailor, Rider Apps)
- **Figma `Mobile` page is the source of truth** for Customer screens.
- Run `flutter create .` once locally to generate `android/` and `ios/` platform folders.
- Use `TailorFitTheme` (`lib/theme/tailorfit_theme.dart`) and `RingTLoader` (`lib/widgets/ring_t_loader.dart`).
- Keep body scanning behind `BodyScanEngine` (`lib/services/body_scan_engine.dart`) and always display the `isEstimate` badge until SMPL-X inference is active.
