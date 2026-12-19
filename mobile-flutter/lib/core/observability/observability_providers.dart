import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/presentation/state/auth_controller.dart';
import 'crash_reporter.dart';

/// Active crash reporter. Defaults to [NoopCrashReporter] for tests and is
/// overridden in `bootstrap.dart` with [FirebaseCrashlyticsReporter] when
/// Firebase is initialized.
final crashReporterProvider = Provider<CrashReporter>(
  (_) => const NoopCrashReporter(),
);

/// Keeps Crashlytics user context (`userId` GUID and `role` only — never PII)
/// synchronized with the signed-in session, clearing both on sign-out.
final crashReporterSessionBinderProvider = Provider<void>((ref) {
  String? lastUserId;
  String? lastRole;

  void sync(AuthState auth) {
    final reporter = ref.read(crashReporterProvider);
    final session = auth.session;
    if (auth.status == AuthStatus.authenticated && session != null) {
      final role = session.role.apiValue;
      if (lastUserId != session.userId || lastRole != role) {
        lastUserId = session.userId;
        lastRole = role;
        unawaited(
          reporter.setUserContext(userId: session.userId, role: role),
        );
      }
      return;
    }

    if (lastUserId != null || lastRole != null) {
      lastUserId = null;
      lastRole = null;
      unawaited(reporter.clearUserContext());
    }
  }

  ref.listen<AuthState>(authControllerProvider, (_, next) => sync(next));
  sync(ref.read(authControllerProvider));
});
