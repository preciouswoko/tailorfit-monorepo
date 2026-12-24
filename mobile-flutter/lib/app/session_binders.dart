import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/services/fcm_notification_service.dart';
import '../core/services/notification_preferences_provider.dart';
import '../core/services/notification_sound_service.dart';
import '../core/storage/preferences_storage.dart';
import '../features/account/presentation/state/account_provider.dart';
import '../features/auth/domain/entities/user_role.dart';
import '../features/auth/presentation/state/auth_controller.dart';
import '../features/customer_orders/presentation/state/customer_orders_list_provider.dart';
import '../features/earnings/presentation/state/earnings_providers.dart';
import '../features/notifications/presentation/state/notifications_provider.dart';
import '../features/premium/presentation/state/premium_providers.dart';
import '../features/rider/presentation/state/rider_offers_provider.dart';
import '../features/rider/presentation/state/rider_profile_provider.dart';
import '../features/rider/presentation/state/rider_trips_provider.dart';
import '../features/tailor_orders/presentation/state/tailor_orders_providers.dart';

/// Invalidates all user-scoped non-autoDispose providers whenever the signed-in
/// user changes, signs out, or signs in, preventing stale state, cached 401
/// failures from logout tear-down, and cross-account PII leaks.
final authSessionCleanupBinderProvider = Provider<void>((ref) {
  String? lastUserId = ref.read(authControllerProvider).session?.userId;

  void resetUserScopedState() {
    ref.invalidate(myUserProfileProvider);
    ref.invalidate(payoutAccountProvider);
    ref.invalidate(payoutBanksProvider);
    ref.invalidate(tailorDebtProvider);
    ref.invalidate(earningsFeedControllerProvider);
    ref.invalidate(customerOrdersListControllerProvider);
    ref.invalidate(tailorOrdersQueueControllerProvider);
    ref.invalidate(riderProfileControllerProvider);
    ref.invalidate(riderOffersControllerProvider);
    ref.invalidate(riderTripsListControllerProvider);
    ref.invalidate(notificationsControllerProvider);
    ref.invalidate(premiumStatusProvider);
    ref.invalidate(scanQuotaProvider);
  }

  ref.listen<AuthState>(authControllerProvider, (_, next) {
    final nextUserId =
        next.status == AuthStatus.authenticated ? next.session?.userId : null;
    if (nextUserId == lastUserId) return;

    final previousUserId = lastUserId;
    lastUserId = nextUserId;

    if (nextUserId != null) {
      // Signing in or switching accounts: clear any cached state/errors
      // immediately before the new role shell reads providers.
      resetUserScopedState();
    } else if (previousUserId != null) {
      // Signing out: wait one microtask so the router can unmount the active
      // shell before invalidation; otherwise watched providers immediately
      // refetch with cleared tokens and cache 401 UnauthorizedFailure.
      Future.microtask(() {
        final current = ref.read(authControllerProvider);
        if (current.status != AuthStatus.authenticated) {
          resetUserScopedState();
        }
      });
    }
  });
});

/// Keeps push in step with the signed-in session and the user's choices: who is
/// signed in, whether push is on, and whether it makes a sound.
final fcmNotificationBinderProvider = Provider<FcmNotificationBinder>((ref) {
  final binder = FcmNotificationBinder(ref);
  ref.onDispose(binder.dispose);
  ref.listen<AuthState>(authControllerProvider, (_, __) => binder.sync());
  ref.listen<NotificationPreferences>(
    notificationPreferencesProvider,
    (_, __) => binder.sync(),
  );
  binder.sync();
  return binder;
});

/// What this phone should be registered for.
typedef _PushTarget = ({String userId, UserRole role, bool soundEnabled});

class FcmNotificationBinder {
  /// False once Firebase confirmed this phone's token is deleted. Anything else
  /// means it may still get pushes, so a clean-up that failed (for example a
  /// sign-out while offline) is tried again the next time the app starts.
  static const String mayReceivePushKey = 'tf_push_may_be_registered';

  final Ref _ref;
  _PushTarget? _wanted;
  _PushTarget? _registered;
  bool _hasSynced = false;
  Future<void> _work = Future<void>.value();
  StreamSubscription<String>? _tokenRefreshSub;
  StreamSubscription<Object?>? _foregroundMessageSub;

  FcmNotificationBinder(this._ref);

  /// Completes when every change so far has been applied.
  @visibleForTesting
  Future<void> get settled => _work;

  void sync() {
    final auth = _ref.read(authControllerProvider);
    final prefs = _ref.read(notificationPreferencesProvider);
    if (!prefs.isLoaded || auth.status == AuthStatus.initializing) return;

    final session = auth.session;
    final wanted = auth.status == AuthStatus.authenticated &&
            session != null &&
            prefs.notificationsEnabled
        ? (
            userId: session.userId,
            role: session.role,
            soundEnabled: prefs.soundEnabled,
          )
        : null;
    if (_hasSynced && wanted == _wanted) return;
    _hasSynced = true;
    _wanted = wanted;

    // One change at a time, so a slow registration can't finish after, and
    // undo, a later switch-off or sign-out.
    _work = _work.then((_) async {
      if (wanted != _wanted) return;
      try {
        await (wanted == null ? _stop() : _start(wanted));
      } catch (_) {
        // Firebase is optional in local/widget-test environments.
      }
    });
  }

  Future<void> _start(_PushTarget target) async {
    final service = _ref.read(fcmNotificationServiceProvider);
    final previous = _registered;
    if (previous != null &&
        (previous.role != target.role ||
            previous.soundEnabled != target.soundEnabled)) {
      await service.unsubscribeRole(
        role: previous.role.apiValue,
        soundEnabled: previous.soundEnabled,
      );
    }
    await _ref
        .read(preferencesStorageProvider)
        .setBool(mayReceivePushKey, true);
    _registered = target;

    final platform = _currentPlatform();
    await service.initForRole(
      role: target.role.apiValue,
      platform: platform,
      soundEnabled: target.soundEnabled,
    );
    await _cancelSubscriptions();
    _tokenRefreshSub = service.onTokenRefresh.listen((token) {
      if (_wanted != target) return;
      unawaited(
        service
            .registerToken(
              token: token,
              platform: platform,
              soundEnabled: target.soundEnabled,
            )
            .catchError((_) {}),
      );
    });
    _foregroundMessageSub = service.onForegroundMessage.listen((_) {
      if (_wanted != target) return;
      unawaited(_ref.read(notificationSoundServiceProvider).play());
      unawaited(
        _ref
            .read(notificationsControllerProvider.notifier)
            .refresh(silent: true),
      );
    });
  }

  /// Deletes the phone's push token, which ends personal and role pushes alike.
  /// The API drops its copy the next time Firebase refuses it, so this works
  /// after sign-out too, when the API can no longer be called.
  Future<void> _stop() async {
    await _cancelSubscriptions();
    _registered = null;
    final storage = _ref.read(preferencesStorageProvider);
    if (await storage.getBool(mayReceivePushKey) == false) return;
    await _ref.read(fcmNotificationServiceProvider).stopReceiving();
    await storage.setBool(mayReceivePushKey, false);
  }

  Future<void> _cancelSubscriptions() async {
    await _tokenRefreshSub?.cancel();
    _tokenRefreshSub = null;
    await _foregroundMessageSub?.cancel();
    _foregroundMessageSub = null;
  }

  static String _currentPlatform() {
    if (kIsWeb) return 'web';
    return switch (defaultTargetPlatform) {
      TargetPlatform.iOS => 'ios',
      TargetPlatform.android => 'android',
      _ => 'other',
    };
  }

  void dispose() => unawaited(_cancelSubscriptions());
}
