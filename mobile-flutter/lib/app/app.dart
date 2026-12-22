import 'dart:async';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../core/observability/observability_providers.dart';
import '../core/security/app_lock_controller.dart';
import '../features/auth/presentation/state/auth_controller.dart';
import '../features/notifications/presentation/state/notifications_realtime.dart';
import '../features/security/domain/services/notification_route_resolver.dart';
import '../shared/themes/app_theme.dart';
import '../shared/themes/theme_mode_provider.dart';
import '../shared/widgets/app_lock_screen.dart';
import 'router/app_router.dart';
import 'session_binders.dart';

/// Raised when the user taps an in-app notification banner/item.
final tappedNotificationTitleProvider = StateProvider<String?>((ref) => null);

class TailorFitApp extends ConsumerStatefulWidget {
  const TailorFitApp({super.key});

  @override
  ConsumerState<TailorFitApp> createState() => _TailorFitAppState();
}

class _TailorFitAppState extends ConsumerState<TailorFitApp>
    with WidgetsBindingObserver {
  StreamSubscription<RemoteMessage>? _fcmTapSub;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    Future.microtask(() async {
      ref.read(authSessionCleanupBinderProvider);
      ref.read(crashReporterSessionBinderProvider);
      ref.read(notificationsRealtimeBinderProvider);
      ref.read(fcmNotificationBinderProvider);
      await ref.read(themeModeProvider.notifier).load();
      await ref.read(appLockControllerProvider.notifier).initialize();
      await ref.read(authControllerProvider.notifier).initialize();
      final auth = ref.read(authControllerProvider);
      ref.read(appLockControllerProvider.notifier).setAuthenticated(
            auth.status == AuthStatus.authenticated,
            restoredFromStorage: auth.status == AuthStatus.authenticated,
          );
      await _attachPushTapHandlers();
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    final lockNotifier = ref.read(appLockControllerProvider.notifier);
    if (state == AppLifecycleState.paused ||
        state == AppLifecycleState.hidden) {
      lockNotifier.onAppPaused();
    } else if (state == AppLifecycleState.resumed) {
      unawaited(lockNotifier.onAppResumed());
    }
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
    WidgetsBinding.instance.removeObserver(this);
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

    ref.listen<AuthState>(authControllerProvider, (prev, next) {
      final wasAuth = prev?.status == AuthStatus.authenticated;
      final isAuth = next.status == AuthStatus.authenticated;
      if (wasAuth != isAuth) {
        ref
            .read(appLockControllerProvider.notifier)
            .setAuthenticated(isAuth);
      }
    });

    final router = ref.watch(appRouterProvider);
    final auth = ref.watch(authControllerProvider);
    final lockState = ref.watch(appLockControllerProvider);
    final themeMode = ref.watch(themeModeProvider);
    final showLockOverlay =
        auth.status == AuthStatus.authenticated && lockState.isLocked;

    return Listener(
      behavior: HitTestBehavior.translucent,
      onPointerDown: (_) =>
          ref.read(appLockControllerProvider.notifier).recordActivity(),
      child: MaterialApp.router(
        title: 'TailorFit',
        debugShowCheckedModeBanner: false,
        theme: AppTheme.light,
        darkTheme: AppTheme.dark,
        themeMode: themeMode,
        routerConfig: router,
        builder: (context, child) {
          return Stack(
            children: [
              if (child != null) child,
              if (showLockOverlay)
                Positioned.fill(
                  child: AppLockScreen(
                    onUsePassword: () =>
                        ref.read(authControllerProvider.notifier).logout(),
                  ),
                ),
            ],
          );
        },
      ),
    );
  }
}
