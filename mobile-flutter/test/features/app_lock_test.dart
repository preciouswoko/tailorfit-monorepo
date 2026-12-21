import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/core/security/app_lock_controller.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';
import 'package:tailorfit_mobile/shared/widgets/app_lock_screen.dart';

class _FakeBiometricAuth implements BiometricAuthenticator {
  bool supported;
  bool nextResult;
  int authCalls = 0;

  _FakeBiometricAuth({this.supported = true, this.nextResult = true});

  @override
  Future<bool> isSupported() async => supported;

  @override
  Future<bool> authenticate({required String reason}) async {
    authCalls++;
    return nextResult;
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  setUp(() {
    SharedPreferences.setMockInitialValues(<String, Object>{});
  });

  group('AppLockController', () {
    test('enables fingerprint only after biometric verification succeeds',
        () async {
      final auth = _FakeBiometricAuth(supported: true, nextResult: false);
      final controller = AppLockController(authenticator: auth);
      await controller.initialize();

      expect(controller.state.biometricSupported, isTrue);
      expect(controller.state.biometricEnabled, isFalse);

      final denied = await controller.setBiometricEnabled(true);
      expect(denied, isFalse);
      expect(controller.state.biometricEnabled, isFalse);

      auth.nextResult = true;
      final allowed = await controller.setBiometricEnabled(true);
      expect(allowed, isTrue);
      expect(controller.state.biometricEnabled, isTrue);
      expect(auth.authCalls, 2);
      controller.dispose();
    });

    test('locks app on resume after inactivity when fingerprint is enabled',
        () async {
      var now = DateTime.utc(2026, 12, 21, 12, 0);
      final auth = _FakeBiometricAuth(supported: true, nextResult: true);
      int? signedOutAfter;

      final controller = AppLockController(
        authenticator: auth,
        now: () => now,
        onInactivitySignOut: (m) async => signedOutAfter = m,
      );
      await controller.initialize();
      await controller.setBiometricEnabled(true);
      await controller.setInactivityTimeoutMinutes(5);
      controller.setAuthenticated(true);

      controller.onAppPaused();
      now = now.add(const Duration(minutes: 6));
      await controller.onAppResumed();

      expect(controller.state.isLocked, isTrue);
      expect(signedOutAfter, isNull);

      final unlocked = await controller.unlockWithBiometrics();
      expect(unlocked, isTrue);
      expect(controller.state.isLocked, isFalse);
      controller.dispose();
    });

    test('signs out after inactivity timeout when fingerprint is disabled',
        () async {
      var now = DateTime.utc(2026, 12, 21, 12, 0);
      final auth = _FakeBiometricAuth(supported: true, nextResult: true);
      int? signedOutAfter;

      final controller = AppLockController(
        authenticator: auth,
        now: () => now,
        onInactivitySignOut: (m) async => signedOutAfter = m,
      );
      await controller.initialize();
      await controller.setInactivityTimeoutMinutes(15);
      controller.setAuthenticated(true);

      controller.onAppPaused();
      now = now.add(const Duration(minutes: 16));
      await controller.onAppResumed();

      expect(signedOutAfter, 15);
      expect(controller.state.isLocked, isFalse);
      controller.dispose();
    });
  });

  group('AppLockScreen & AppLockSettingsSheet', () {
    testWidgets('AppLockScreen unlocks via fingerprint button and has fallback',
        (tester) async {
      final auth = _FakeBiometricAuth(supported: true, nextResult: false);
      var usedPassword = false;

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            biometricAuthenticatorProvider.overrideWithValue(auth),
            inactivitySignOutCallbackProvider.overrideWithValue(null),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: AppLockScreen(
              onUsePassword: () => usedPassword = true,
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('TailorFit Locked'), findsOneWidget);
      expect(find.byKey(const Key('app_lock_unlock_button')), findsOneWidget);

      await tester.tap(find.byKey(const Key('app_lock_password_fallback_button')));
      await tester.pumpAndSettle();
      expect(usedPassword, isTrue);
    });

    testWidgets('AppLockSettingsSheet toggles fingerprint and selects timeout',
        (tester) async {
      final auth = _FakeBiometricAuth(supported: true, nextResult: true);
      late ProviderContainer container;

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            biometricAuthenticatorProvider.overrideWithValue(auth),
            inactivitySignOutCallbackProvider.overrideWithValue(null),
          ],
          child: Consumer(
            builder: (context, ref, _) {
              container = ProviderScope.containerOf(context);
              return MaterialApp(
                theme: AppTheme.light,
                home: const Scaffold(body: AppLockSettingsSheet()),
              );
            },
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Fingerprint & Session Timeout'), findsOneWidget);
      await tester.tap(find.byKey(const Key('biometric_lock_switch')));
      await tester.pumpAndSettle();
      expect(container.read(appLockControllerProvider).biometricEnabled, isTrue);

      await tester.tap(find.byKey(const Key('inactivity_timeout_5')));
      await tester.pumpAndSettle();
      expect(
        container.read(appLockControllerProvider).inactivityTimeoutMinutes,
        5,
      );
    });
  });
}
