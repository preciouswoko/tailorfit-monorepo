# mobile-flutter (Customer, Tailor, Rider Apps)
- **Figma `Mobile` page is the source of truth** for Customer screens.
- `android/` and `ios/` are committed and configured (see README). Android and iOS are the only supported platforms. CI uses Flutter 3.44.9.
- Feature-first layout (`docs/standards/05-flutter.md`): `lib/app/`, `lib/core/`, `lib/shared/`, and `lib/features/<feature>/{data,domain,presentation}/`.
- Use `AppTheme` (`lib/shared/themes/app_theme.dart`) and `RingTLoader` (`lib/shared/widgets/ring_t_loader.dart`) for every loading state.
- Keep body scanning routed through `ScanRepository` (`lib/features/measure/domain/repositories/measurement_repository.dart`) and the backend `/api/scans` endpoints, always displaying the `isEstimate` badge until SMPL-X inference is active.
