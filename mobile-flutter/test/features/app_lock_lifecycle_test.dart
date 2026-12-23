import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/app/app.dart';
import 'package:tailorfit_mobile/core/security/app_lock_controller.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/shared/widgets/app_lock_screen.dart';

class _RefusingBiometrics implements BiometricAuthenticator {
  @override
  Future<bool> isSupported() async => true;

  @override
  Future<bool> authenticate({required String reason}) async => false;
}

/// Restores a stored session the way a cold start does.
class _RestoredAuthController extends AuthController {
  void requireTerms() =>
      state = state.copyWith(status: AuthStatus.termsRequired);

  @override
  AuthState build() => const AuthState.initializing();

  @override
  Future<void> initialize() async {
    await Future<void>.delayed(Duration.zero);
    state = AuthState(
      status: AuthStatus.authenticated,
      session: AuthSession(
        accessToken: 'access',
        refreshToken: 'refresh',
        userId: 'user-1',
        email: 'ada@example.com',
        role: UserRole.customer,
        accessTokenExpiresAtUtc: DateTime.utc(2100),
      ),
    );
  }
}

void main() {
  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  testWidgets('a cold start with fingerprint lock on opens locked',
      (tester) async {
    SharedPreferences.setMockInitialValues({'tf_biometric_lock_enabled': true});
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          biometricAuthenticatorProvider
              .overrideWithValue(_RefusingBiometrics()),
          authControllerProvider.overrideWith(_RestoredAuthController.new),
        ],
        child: const TailorFitApp(),
      ),
    );
    for (var i = 0; i < 10; i++) {
      await tester.pump(const Duration(milliseconds: 50));
    }

    expect(find.byType(AppLockScreen), findsOneWidget);

    await tester.pumpWidget(const SizedBox());
    await tester.pump(const Duration(minutes: 1));
  });

  test('the hidden event Android and iOS send on the way back keeps the '
      'time the app was really left', () async {
    SharedPreferences.setMockInitialValues({'tf_biometric_lock_enabled': true});
    var now = DateTime.utc(2026, 12, 23, 9);
    final controller = AppLockController(
      authenticator: _RefusingBiometrics(),
      now: () => now,
    );
    await controller.initialize();
    controller.setAuthenticated(true);

    controller.onAppPaused(); // hidden
    controller.onAppPaused(); // paused
    now = now.add(const Duration(minutes: 30));
    controller.onAppPaused(); // hidden again, just before resumed
    await controller.onAppResumed();

    expect(controller.state.isLocked, isTrue);
    controller.dispose();
  });

  testWidgets('waiting for new terms does not open a locked app',
      (tester) async {
    SharedPreferences.setMockInitialValues({'tf_biometric_lock_enabled': true});
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          biometricAuthenticatorProvider
              .overrideWithValue(_RefusingBiometrics()),
          authControllerProvider.overrideWith(_RestoredAuthController.new),
        ],
        child: const TailorFitApp(),
      ),
    );
    for (var i = 0; i < 10; i++) {
      await tester.pump(const Duration(milliseconds: 50));
    }
    final container = ProviderScope.containerOf(
      tester.element(find.byType(TailorFitApp)),
    );
    final auth = container.read(authControllerProvider.notifier)
        as _RestoredAuthController;
    auth.requireTerms();
    await tester.pump(const Duration(milliseconds: 50));

    expect(find.byType(AppLockScreen), findsOneWidget);

    await tester.pumpWidget(const SizedBox());
    await tester.pump(const Duration(minutes: 1));
  });

  test('turning fingerprint off forgets the saved sign-in details', () async {
    SharedPreferences.setMockInitialValues({'tf_biometric_lock_enabled': true});
    var forgotten = 0;
    final controller = AppLockController(
      authenticator: _RefusingBiometrics(),
      onBiometricDisabled: () async => forgotten++,
    );
    await controller.initialize();

    await controller.setBiometricEnabled(false);

    expect(forgotten, 1);
    expect(controller.state.biometricEnabled, isFalse);
    controller.dispose();
  });
}
