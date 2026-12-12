---
trigger: glob
globs: mobile-flutter/**
---

# mobile-flutter rules (Customer, Tailor and Rider apps)

Read `docs/standards/05-flutter.md` and `.agents/rules/design-tokens.md` before changing anything here.

- Figma `Mobile` page is the source of truth for customer screens; `assets/brand/tailorfit-ecosystem-design.html` for tailor and rider screens.
- Android and iOS are the only supported platforms. CI uses Flutter 3.44.9 and runs `flutter pub get`, `flutter analyze`, `flutter test`, `flutter build apk --debug` in `mobile-flutter/`. Run all four before you push. A Flutter web build is fine for screenshots only.
- Feature-first layout: `lib/app/`, `lib/core/`, `lib/shared/`, `lib/features/<feature>/{data,domain,presentation}/`. Riverpod for state, GoRouter for routes, the shared Dio client for HTTP. Copy the patterns in `lib/features/measure` and `lib/features/tailor_studio`.
- No business logic in widgets. Repositories in `data/`, entities and interfaces in `domain/`, pages and widgets in `presentation/`.
- Styling: `AppTheme`, `AppColors`, `AppTextStyles` only. No hex colours or font families in features.
- Every loading state uses `RingTLoader` (`lib/shared/widgets/ring_t_loader.dart`). Every screen has empty, loading, error and offline states.
- Body scans go through `ScanRepository` and the backend `/api/scans` endpoints. Always show the `isEstimate` badge until SMPL-X inference is live. Never call a placeholder estimate a 3D scan.
- Body measurements, handover codes and tokens are never written to disk (except tokens in secure storage) and never logged.
- Money is integer kobo end to end; format with `CurrencyFormatter` for display only.
- The server decides which actions are allowed (`nextActions`); the app never works out state transitions itself.
- One SignalR connection for the whole app (`RealtimeNotificationService`); features subscribe to named events.
- Notification taps are resolved in `NotificationRouteResolver`, and the route must depend on the signed-in role.
- Add widget tests for new screens and unit tests for repositories and mappers.
