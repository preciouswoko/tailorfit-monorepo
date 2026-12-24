import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/network/api_client.dart';
import '../core/services/fcm_notification_service.dart';
import '../core/services/notification_preferences_provider.dart';
import '../core/services/notification_sound_service.dart';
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

/// Keeps FCM permission, device-token registration, token refresh, and role
/// topics in sync with the signed-in session.
final fcmNotificationBinderProvider = Provider<FcmNotificationBinder>((ref) {
  final binder = FcmNotificationBinder(ref);
  ref.onDispose(binder.dispose);
  ref.listen<AuthState>(
    authControllerProvider,
    (_, next) => binder.sync(next, ref.read(notificationPreferencesProvider)),
  );
  ref.listen<NotificationPreferences>(
    notificationPreferencesProvider,
    (_, prefs) => binder.sync(ref.read(authControllerProvider), prefs),
  );
  binder.sync(
    ref.read(authControllerProvider),
    ref.read(notificationPreferencesProvider),
  );
  return binder;
});

class FcmNotificationBinder {
  final Ref _ref;
  String? _registeredUserId;
  UserRole? _registeredRole;
  bool? _registeredSoundEnabled;
  StreamSubscription<String>? _tokenRefreshSub;
  StreamSubscription<Object?>? _foregroundMessageSub;

  FcmNotificationBinder(this._ref);

  void sync(AuthState auth, NotificationPreferences prefs) {
    final session = auth.session;
    if (auth.status == AuthStatus.authenticated &&
        session != null &&
        prefs.notificationsEnabled) {
      if (_registeredUserId != session.userId ||
          _registeredRole != session.role) {
        final previousRole = _registeredRole;
        _registeredUserId = session.userId;
        _registeredRole = session.role;
        _registeredSoundEnabled = prefs.soundEnabled;
        unawaited(
          _registerForSession(
            session.role,
            previousRole,
            soundEnabled: prefs.soundEnabled,
          ),
        );
      } else if (_registeredSoundEnabled != prefs.soundEnabled) {
        _registeredSoundEnabled = prefs.soundEnabled;
        unawaited(_updateForegroundSound(prefs.soundEnabled));
      }
      return;
    }

    if (_registeredUserId != null || _registeredRole != null) {
      final previousRole = _registeredRole;
      _registeredUserId = null;
      _registeredRole = null;
      _registeredSoundEnabled = null;
      unawaited(_cleanup(previousRole));
    }
  }

  Future<void> _registerForSession(
    UserRole role,
    UserRole? previousRole, {
    required bool soundEnabled,
  }) async {
    try {
      final service = FcmNotificationService(dio: _ref.read(apiClientProvider));
      if (previousRole != null && previousRole != role) {
        await service.unsubscribeRole(role: previousRole.apiValue);
      }
      final platform = _currentPlatform();
      await service.initForRole(
        role: role.apiValue,
        platform: platform,
        soundEnabled: soundEnabled,
      );
      await _tokenRefreshSub?.cancel();
      _tokenRefreshSub = service.onTokenRefresh.listen((token) {
        final current = _ref.read(authControllerProvider);
        if (current.status != AuthStatus.authenticated) return;
        unawaited(
          service
              .registerToken(token: token, platform: platform)
              .catchError((_) {}),
        );
      });
      await _foregroundMessageSub?.cancel();
      _foregroundMessageSub = service.onForegroundMessage.listen((_) {
        final current = _ref.read(authControllerProvider);
        if (current.status != AuthStatus.authenticated) return;
        unawaited(_ref.read(notificationSoundServiceProvider).play());
        unawaited(
          _ref
              .read(notificationsControllerProvider.notifier)
              .refresh(silent: true),
        );
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  Future<void> _updateForegroundSound(bool soundEnabled) async {
    try {
      final service = FcmNotificationService(dio: _ref.read(apiClientProvider));
      await service.setForegroundPresentation(
        alert: true,
        badge: true,
        sound: soundEnabled,
      );
    } catch (_) {}
  }

  Future<void> _cleanup(UserRole? previousRole) async {
    await _tokenRefreshSub?.cancel();
    _tokenRefreshSub = null;
    await _foregroundMessageSub?.cancel();
    _foregroundMessageSub = null;
    if (previousRole == null) return;
    try {
      final service = FcmNotificationService(dio: _ref.read(apiClientProvider));
      await service.setForegroundPresentation(
        alert: false,
        badge: false,
        sound: false,
      );
      await service.unsubscribeRole(role: previousRole.apiValue);
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  static String _currentPlatform() {
    if (kIsWeb) return 'web';
    return switch (defaultTargetPlatform) {
      TargetPlatform.iOS => 'ios',
      TargetPlatform.android => 'android',
      _ => 'other',
    };
  }

  void dispose() {
    unawaited(_tokenRefreshSub?.cancel());
    _tokenRefreshSub = null;
    unawaited(_foregroundMessageSub?.cancel());
    _foregroundMessageSub = null;
  }
}
