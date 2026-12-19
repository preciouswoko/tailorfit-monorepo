import 'dart:async';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../core/observability/observability_providers.dart';
import '../features/auth/presentation/state/auth_controller.dart';
import '../features/notifications/presentation/state/notifications_realtime.dart';
import '../features/security/domain/services/notification_route_resolver.dart';
import '../shared/themes/app_theme.dart';
import 'router/app_router.dart';
import 'session_binders.dart';

/// Raised when the user taps an in-app notification banner/item.
final tappedNotificationTitleProvider = StateProvider<String?>((ref) => null);

class TailorFitApp extends ConsumerStatefulWidget {
  const TailorFitApp({super.key});

  @override
  ConsumerState<TailorFitApp> createState() => _TailorFitAppState();
}

class _TailorFitAppState extends ConsumerState<TailorFitApp> {
  StreamSubscription<RemoteMessage>? _fcmTapSub;

  @override
  void initState() {
    super.initState();
    Future.microtask(() async {
      ref.read(authSessionCleanupBinderProvider);
      ref.read(crashReporterSessionBinderProvider);
      ref.read(notificationsRealtimeBinderProvider);
      ref.read(fcmNotificationBinderProvider);
      await ref.read(authControllerProvider.notifier).initialize();
      await _attachPushTapHandlers();
    });
  }

  Future<void> _attachPushTapHandlers() async {
    try {
      final initial = await FirebaseMessaging.instance.getInitialMessage();
      if (initial != null) {
        _openNotificationRoute(
          initial.notification?.title ?? initial.data['title']?.toString(),
          orderId:
              (initial.data['orderId'] ?? initial.data['OrderId'])?.toString(),
          tripId:
              (initial.data['tripId'] ?? initial.data['TripId'])?.toString(),
        );
      }
      _fcmTapSub = FirebaseMessaging.onMessageOpenedApp.listen((message) {
        _openNotificationRoute(
          message.notification?.title ?? message.data['title']?.toString(),
          orderId:
              (message.data['orderId'] ?? message.data['OrderId'])?.toString(),
          tripId:
              (message.data['tripId'] ?? message.data['TripId'])?.toString(),
        );
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  void _openNotificationRoute(
    String? title, {
    String? orderId,
    String? tripId,
  }) {
    final auth = ref.read(authControllerProvider);
    final role = auth.session?.role;
    if (auth.status != AuthStatus.authenticated || role == null) return;
    final route = NotificationRouteResolver.routeForTitle(
      title,
      role,
      orderId: orderId,
      tripId: tripId,
    );
    if (route == null) return;
    if (route.startsWith('/tailor?') ||
        route.startsWith('/customer?') ||
        route.startsWith('/rider?')) {
      ref.read(appRouterProvider).go(route);
    } else {
      ref.read(appRouterProvider).push(route);
    }
  }

  @override
  void dispose() {
    _fcmTapSub?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<String?>(tappedNotificationTitleProvider, (_, title) {
      if (title != null) {
        _openNotificationRoute(title);
        ref.read(tappedNotificationTitleProvider.notifier).state = null;
      }
    });

    final router = ref.watch(appRouterProvider);
    return MaterialApp.router(
      title: 'TailorFit',
      debugShowCheckedModeBanner: false,
      theme: AppTheme.light,
      routerConfig: router,
    );
  }
}
