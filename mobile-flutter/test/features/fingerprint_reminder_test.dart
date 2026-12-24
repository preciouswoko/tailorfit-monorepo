import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/core/security/app_lock_controller.dart';
import 'package:tailorfit_mobile/core/security/biometric_login_store.dart';
import 'package:tailorfit_mobile/core/security/fingerprint_reminder_controller.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';
import 'package:tailorfit_mobile/shared/widgets/fingerprint_reminder_card.dart';

class _FakeBiometrics implements BiometricAuthenticator {
  final bool supported;
  final bool accepts;

  _FakeBiometrics({this.supported = true, this.accepts = true});

  @override
  Future<bool> isSupported() async => supported;

  @override
  Future<bool> authenticate({required String reason}) async => accepts;
}

class _SignedIn extends AuthController {
  final UserRole role;

  _SignedIn(this.role);

  @override
  AuthState build() => AuthState(
        status: AuthStatus.authenticated,
        session: AuthSession(
          accessToken: 'access',
          refreshToken: 'refresh',
          userId: 'user-1',
          email: 'ada@example.com',
          role: role,
          accessTokenExpiresAtUtc: DateTime.utc(2100),
        ),
      );
}

class _FakeSavedSignIns implements BiometricLoginStore {
  final UserRole? savedRole;

  _FakeSavedSignIns(this.savedRole);

  @override
  Future<SavedBiometricCredential?> readForRole(UserRole role) async =>
      role == savedRole
          ? SavedBiometricCredential(
              identifier: 'ada@example.com',
              password: 'Password123!',
              role: role,
            )
          : null;

  @override
  Future<void> clearAll() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

final _card = find.byKey(const Key('fingerprint_reminder_card'));
final _turnOn = find.byKey(const Key('fingerprint_reminder_turn_on'));
final _notNow = find.byKey(const Key('fingerprint_reminder_not_now'));

void main() {
  var now = DateTime.utc(2026, 12, 24, 9);

  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  setUp(() {
    SharedPreferences.setMockInitialValues(<String, Object>{});
    now = DateTime.utc(2026, 12, 24, 9);
  });

  /// Opens the app afresh; what was stored on the phone stays.
  Future<ProviderContainer> open(
    WidgetTester tester, {
    BiometricAuthenticator? biometrics,
    UserRole role = UserRole.customer,
    UserRole? savedSignInRole,
  }) async {
    await tester.pumpWidget(const SizedBox());
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          biometricAuthenticatorProvider
              .overrideWithValue(biometrics ?? _FakeBiometrics()),
          inactivitySignOutCallbackProvider.overrideWithValue(null),
          biometricLoginStoreProvider
              .overrideWithValue(_FakeSavedSignIns(savedSignInRole)),
          authControllerProvider.overrideWith(() => _SignedIn(role)),
          fingerprintReminderClockProvider.overrideWithValue(() => now),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const Scaffold(body: FingerprintReminderCard()),
        ),
      ),
    );
    final container = ProviderScope.containerOf(
      tester.element(find.byType(FingerprintReminderCard)),
    );
    await container.read(appLockControllerProvider.notifier).initialize();
    await tester.pumpAndSettle();
    return container;
  }

  for (final role in [UserRole.customer, UserRole.tailor, UserRole.rider]) {
    testWidgets('a ${role.apiValue} without fingerprint is reminded',
        (tester) async {
      await open(tester, role: role);
      expect(_card, findsOneWidget);
    });
  }

  testWidgets('a phone without fingerprint or screen lock is never reminded',
      (tester) async {
    await open(tester, biometrics: _FakeBiometrics(supported: false));
    expect(_card, findsNothing);
  });

  testWidgets('someone who already signs in by fingerprint is not reminded',
      (tester) async {
    await open(tester, savedSignInRole: UserRole.customer);
    expect(_card, findsNothing);
  });

  testWidgets('Turn on enables fingerprint and the reminder never returns',
      (tester) async {
    final container = await open(tester);
    await tester.tap(_turnOn);
    await tester.pumpAndSettle();

    expect(container.read(appLockControllerProvider).biometricEnabled, isTrue);
    expect(_card, findsNothing);
    expect(find.textContaining('Fingerprint unlock is on'), findsOneWidget);

    // Turning it off later is a choice, not something to nag about.
    await container
        .read(appLockControllerProvider.notifier)
        .setBiometricEnabled(false);
    now = now.add(const Duration(days: 365));
    await open(tester);
    expect(_card, findsNothing);
  });

  testWidgets('cancelling the fingerprint check leaves the reminder in place',
      (tester) async {
    final container =
        await open(tester, biometrics: _FakeBiometrics(accepts: false));
    await tester.tap(_turnOn);
    await tester.pumpAndSettle();

    expect(container.read(appLockControllerProvider).biometricEnabled, isFalse);
    expect(_card, findsOneWidget);
    expect(find.textContaining('still off'), findsOneWidget);
  });

  testWidgets('Not now waits 7 days, then 30 days, then stops for good',
      (tester) async {
    await open(tester);
    for (final days in [7, 30]) {
      await tester.tap(_notNow);
      await tester.pumpAndSettle();
      expect(_card, findsNothing);

      now = now.add(Duration(days: days) - const Duration(minutes: 1));
      await open(tester);
      expect(_card, findsNothing);

      now = now.add(const Duration(minutes: 1));
      await open(tester);
      expect(_card, findsOneWidget);
    }

    await tester.tap(_notNow);
    await tester.pumpAndSettle();
    now = now.add(const Duration(days: 365));
    await open(tester);
    expect(_card, findsNothing);
  });
}
