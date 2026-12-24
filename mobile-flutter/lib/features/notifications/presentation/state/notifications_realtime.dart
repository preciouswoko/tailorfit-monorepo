import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/config/app_config.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/services/notification_sound_service.dart';
import '../../../../core/services/realtime_notification_service.dart';
import '../../../auth/domain/entities/auth_session.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import 'notifications_provider.dart';

final realtimeNotificationServiceProvider =
    Provider<RealtimeNotificationService>((ref) {
  final service = RealtimeNotificationService();
  ref.onDispose(service.dispose);
  return service;
});

final notificationsRealtimeBinderProvider =
    Provider<NotificationsRealtimeBinder>((ref) {
  final binder = NotificationsRealtimeBinder(ref);
  WidgetsBinding.instance.addObserver(binder);
  ref.onDispose(() {
    WidgetsBinding.instance.removeObserver(binder);
    binder.dispose();
  });
  ref.listen<AuthState>(authControllerProvider, (_, next) => binder.sync(next));
  binder.sync(ref.read(authControllerProvider));
  return binder;
});

/// Keeps the SignalR notification stream in sync with the auth session: connect
/// after sign-in (or session restore), disconnect on sign-out or session expiry,
/// and refresh the inbox when the app returns to the foreground.
class NotificationsRealtimeBinder with WidgetsBindingObserver {
  final Ref _ref;
  String? _connectedUserId;
  bool _connecting = false;

  NotificationsRealtimeBinder(this._ref);

  void sync(AuthState auth) {
    final session = auth.session;
    if (auth.status == AuthStatus.authenticated && session != null) {
      if (_connectedUserId != session.userId) unawaited(_connect(session));
      return;
    }
    if (_connectedUserId != null) unawaited(_disconnect());
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state != AppLifecycleState.resumed) return;
    final auth = _ref.read(authControllerProvider);
    final session = auth.session;
    if (auth.status != AuthStatus.authenticated || session == null) return;
    // A first connect that failed (offline, hub down) leaves no connection;
    // try again now that the user is back in the app.
    if (_connectedUserId == null && !_connecting) {
      unawaited(_connect(session));
      return;
    }
    unawaited(
      _ref.read(notificationsControllerProvider.notifier).refresh(silent: true),
    );
  }

  Future<void> _connect(AuthSession session) async {
    if (_connecting) return;
    _connecting = true;
    _connectedUserId = session.userId;
    try {
      await _ref.read(realtimeNotificationServiceProvider).disconnect();
      final config = _ref.read(appConfigProvider);
      await _ref.read(realtimeNotificationServiceProvider).connect(
            hubUrl: '${config.apiBaseUrl}${ApiPaths.realtimeHub}',
            accessTokenFactory: () =>
                _ref.read(tokenRefresherProvider).getFreshAccessToken(),
            onNotification: (_) {
              // Never log or surface the payload here: notification bodies are private.
              unawaited(_ref.read(notificationSoundServiceProvider).play());
              unawaited(
                _ref
                    .read(notificationsControllerProvider.notifier)
                    .refresh(silent: true),
              );
            },
          );
    } catch (error) {
      _connectedUserId = null;
      // Connection failures (offline, hub down) must never block sign-in.
      debugPrint(
        'Realtime notifications unavailable (${error.runtimeType}).',
      );
    } finally {
      _connecting = false;
    }

    final current = _ref.read(authControllerProvider);
    if (current.status != AuthStatus.authenticated ||
        current.session?.userId != session.userId) {
      await _ref.read(realtimeNotificationServiceProvider).disconnect();
      _connectedUserId = null;
      return;
    }

    // The HTTP list is the source of truth for the badge, even when SignalR is down.
    unawaited(
      _ref.read(notificationsControllerProvider.notifier).refresh(silent: true),
    );
  }

  Future<void> _disconnect() async {
    _connectedUserId = null;
    await _ref.read(realtimeNotificationServiceProvider).disconnect();
    _ref.read(notificationsControllerProvider.notifier).clear();
  }

  void dispose() {
    // The realtime service provider owns the connection and stops it on its own
    // dispose; the binder only tracks which user is connected.
    _connectedUserId = null;
  }
}
