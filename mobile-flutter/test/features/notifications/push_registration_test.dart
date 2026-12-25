import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/app/session_binders.dart';
import 'package:tailorfit_mobile/core/services/fcm_notification_service.dart';
import 'package:tailorfit_mobile/core/services/notification_preferences_provider.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';

class _FakePush implements FcmNotificationService {
  final List<String> calls = [];
  bool offline = false;
  Completer<void>? holdRegistration;

  @override
  Stream<String> get onTokenRefresh => const Stream.empty();

  @override
  Stream<RemoteMessage> get onForegroundMessage => const Stream.empty();

  @override
  Future<String?> initForRole({
    required String role,
    required String platform,
    bool soundEnabled = true,
  }) async {
    await holdRegistration?.future;
    calls.add('register $role ${soundEnabled ? 'sound' : 'silent'}');
    return 'token';
  }

  @override
  Future<void> unsubscribeRole({
    required String role,
    required bool soundEnabled,
  }) async =>
      calls.add('leave $role ${soundEnabled ? 'sound' : 'silent'}');

  @override
  Future<void> stopReceiving() async {
    if (offline) throw TimeoutException('offline');
    calls.add('stop');
  }

  @override
  Future<void> registerToken({
    required String token,
    required String platform,
    required bool soundEnabled,
  }) async {}

  @override
  Future<void> setForegroundPresentation({
    required bool alert,
    required bool badge,
    required bool sound,
  }) async {}
}

class _FakeAuth extends AuthController {
  final AuthState initial;
  _FakeAuth(this.initial);

  @override
  AuthState build() => initial;

  void signOutLocally() =>
      state = const AuthState(status: AuthStatus.unauthenticated);
}

final _signedIn = AuthState(
  status: AuthStatus.authenticated,
  session: AuthSession(
    userId: 'user-1',
    email: 'user@example.com',
    role: UserRole.customer,
    accessToken: 'access',
    refreshToken: 'refresh',
    accessTokenExpiresAtUtc: DateTime.utc(2099),
  ),
);

void main() {
  late _FakePush push;

  Future<ProviderContainer> start({
    AuthState? auth,
    Map<String, Object> saved = const {},
    bool settle = true,
  }) async {
    SharedPreferences.setMockInitialValues(saved);
    final container = ProviderContainer(
      overrides: [
        authControllerProvider.overrideWith(() => _FakeAuth(auth ?? _signedIn)),
        fcmNotificationServiceProvider.overrideWithValue(push),
      ],
    );
    addTearDown(container.dispose);
    container.read(fcmNotificationBinderProvider);
    if (settle) {
      await _settle(container);
    } else {
      await pumpEventQueue();
    }
    return container;
  }

  setUp(() => push = _FakePush());

  test('turning push off deletes the token, and on registers again', () async {
    final container = await start();
    final prefs = container.read(notificationPreferencesProvider.notifier);

    await prefs.setNotificationsEnabled(false);
    await _settle(container);
    await prefs.setNotificationsEnabled(true);
    await _settle(container);

    expect(push.calls,
        ['register Customer sound', 'stop', 'register Customer sound']);
  });

  test('signing out deletes the token', () async {
    final container = await start();

    (container.read(authControllerProvider.notifier) as _FakeAuth)
        .signOutLocally();
    await _settle(container);

    expect(push.calls, ['register Customer sound', 'stop']);
  });

  test('a phone with push off is never registered at start', () async {
    await start(saved: {
      NotificationPreferencesController.notificationsEnabledKey: false,
      FcmNotificationBinder.mayReceivePushKey: false,
    });

    expect(push.calls, isEmpty);
  });

  test('nothing happens while the session is still being restored', () async {
    await start(auth: const AuthState.initializing());

    expect(push.calls, isEmpty);
  });

  test('a switch-off that failed offline is tried again at the next start',
      () async {
    push.offline = true;
    final container = await start();
    await container
        .read(notificationPreferencesProvider.notifier)
        .setNotificationsEnabled(false);
    await _settle(container);
    expect(push.calls, ['register Customer sound']);

    push = _FakePush();
    await start(saved: {
      NotificationPreferencesController.notificationsEnabledKey: false,
      FcmNotificationBinder.mayReceivePushKey: true,
    });

    expect(push.calls, ['stop']);
  });

  test('changing the sound moves the phone to the matching pushes', () async {
    final container = await start();

    await container
        .read(notificationPreferencesProvider.notifier)
        .setSoundEnabled(false);
    await _settle(container);

    expect(push.calls, [
      'register Customer sound',
      'leave Customer sound',
      'register Customer silent',
    ]);
  });

  test('a slow registration cannot undo a later switch-off', () async {
    push.holdRegistration = Completer<void>();
    final container = await start(settle: false);
    await container
        .read(notificationPreferencesProvider.notifier)
        .setNotificationsEnabled(false);
    push.holdRegistration!.complete();
    await _settle(container);

    expect(push.calls, ['register Customer sound', 'stop']);
  });
}

Future<void> _settle(ProviderContainer container) async {
  await pumpEventQueue();
  await container.read(fcmNotificationBinderProvider).settled;
}
