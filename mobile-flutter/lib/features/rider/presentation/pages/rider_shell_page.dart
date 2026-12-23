import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../earnings/presentation/pages/earnings_page.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';
import '../../../popups/presentation/widgets/popup_modal_host.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../state/rider_location_ping_provider.dart';
import '../state/rider_offers_provider.dart';
import '../state/rider_profile_provider.dart';
import '../state/rider_trips_provider.dart';
import '../widgets/rider_profile_section.dart';
import 'rider_onboarding_page.dart';
import 'rider_trips_page.dart';

class RiderShellPage extends ConsumerStatefulWidget {
  final String? initialTab;
  final String? offerTripId;
  final String? orderId;

  const RiderShellPage({
    super.key,
    this.initialTab,
    this.offerTripId,
    this.orderId,
  });

  @override
  ConsumerState<RiderShellPage> createState() => _RiderShellPageState();
}

class _RiderShellPageState extends ConsumerState<RiderShellPage>
    with WidgetsBindingObserver {
  late int _tabIndex;
  StreamSubscription<RemoteMessage>? _fcmMessageSub;
  final Set<String> _seenNotificationIds = <String>{};

  static const _tabs = [
    ('Trips', Icons.local_shipping_outlined),
    ('Earnings', Icons.payments_outlined),
    ('Profile', Icons.person_outline),
  ];

  static int _tabIndexFromQuery(String? tab) => switch (tab?.toLowerCase()) {
        'earnings' || 'payouts' => 1,
        'profile' => 2,
        _ => 0,
      };

  @override
  void initState() {
    super.initState();
    _tabIndex = _tabIndexFromQuery(widget.initialTab);
    WidgetsBinding.instance.addObserver(this);
    final existing = ref.read(notificationsControllerProvider).items;
    for (final item in existing) {
      _seenNotificationIds.add(item.id);
    }
    _attachPushListener();
    Future.microtask(() {
      if (!mounted) return;
      _handleQueryIntents(
        offerTripId: widget.offerTripId,
        orderId: widget.orderId,
      );
    });
  }

  @override
  void didUpdateWidget(covariant RiderShellPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.initialTab != oldWidget.initialTab &&
        widget.initialTab != null) {
      setState(() => _tabIndex = _tabIndexFromQuery(widget.initialTab));
    }
    if (widget.offerTripId != oldWidget.offerTripId ||
        widget.orderId != oldWidget.orderId) {
      _handleQueryIntents(
        offerTripId: widget.offerTripId,
        orderId: widget.orderId,
      );
    }
  }

  Future<void> _handleQueryIntents({
    String? offerTripId,
    String? orderId,
  }) async {
    if (offerTripId != null && offerTripId.trim().isNotEmpty) {
      await ref
          .read(riderOffersControllerProvider.notifier)
          .refreshNow(highlightTripId: offerTripId.trim());
    }
    if (orderId != null && orderId.trim().isNotEmpty) {
      final tripId = await ref
          .read(riderTripsListControllerProvider.notifier)
          .findActiveTripIdForOrder(orderId.trim());
      if (tripId != null && mounted) {
        await context.push('/rider/trips/$tripId');
      }
    }
  }

  void _attachPushListener() {
    try {
      _fcmMessageSub = FirebaseMessaging.onMessage.listen((message) {
        if (!mounted) return;
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        final tripId =
            (message.data['tripId'] ?? message.data['TripId'])?.toString();
        final orderId =
            (message.data['orderId'] ?? message.data['OrderId'])?.toString();
        final role = ref.read(authControllerProvider).session?.role;
        if (NotificationRouteResolver.isRiderOfferNotification(title, role)) {
          ref
              .read(riderOffersControllerProvider.notifier)
              .refreshNow(highlightTripId: tripId);
        }
        if (NotificationRouteResolver.isRiderTripRefreshNotification(
          role: role,
          title: title,
          tripId: tripId,
          orderId: orderId,
        )) {
          ref
              .read(riderTripsListControllerProvider.notifier)
              .refresh(silent: true);
          ref.read(riderProfileControllerProvider.notifier).load(silent: true);
        }
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) {
      ref.read(riderProfileControllerProvider.notifier).load(silent: true);
      if (ref.read(riderProfileControllerProvider).isOnline) {
        ref.read(riderOffersControllerProvider.notifier).refreshNow();
      }
      ref.read(riderTripsListControllerProvider.notifier).refresh(silent: true);
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _fcmMessageSub?.cancel();
    super.dispose();
  }

  void _handleNotificationsUpdate(NotificationsState next) {
    final role = ref.read(authControllerProvider).session?.role;
    String? offerHighlightTripId;
    var shouldRefreshOffers = false;
    var shouldRefreshTrips = false;

    for (final item in next.items) {
      final isNew = _seenNotificationIds.add(item.id);
      if (!isNew) continue;
      if (NotificationRouteResolver.isRiderOfferNotification(
        item.title,
        role,
      )) {
        shouldRefreshOffers = true;
        offerHighlightTripId ??= item.tripId;
      }
      if (NotificationRouteResolver.isRiderTripRefreshNotification(
        role: role,
        title: item.title,
        tripId: item.tripId,
        orderId: item.orderId,
      )) {
        shouldRefreshTrips = true;
      }
    }

    if (shouldRefreshOffers) {
      ref
          .read(riderOffersControllerProvider.notifier)
          .refreshNow(highlightTripId: offerHighlightTripId);
    }
    if (shouldRefreshTrips) {
      ref.read(riderTripsListControllerProvider.notifier).refresh(silent: true);
      ref.read(riderProfileControllerProvider.notifier).load(silent: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    // Keep location ping scheduler synced with online status, active trips, and sign-out.
    ref.watch(riderLocationPingBinderProvider);
    ref.listen<NotificationsState>(
      notificationsControllerProvider,
      (_, next) => _handleNotificationsUpdate(next),
    );

    final profileState = ref.watch(riderProfileControllerProvider);
    final current = _tabs[_tabIndex];
    final Widget primaryTabChild;
    if (!profileState.hasLoaded && profileState.isLoading) {
      primaryTabChild = const RingTLoadingView(
        message: 'Loading rider profile...',
      );
    } else if (!profileState.hasLoaded && profileState.error != null) {
      primaryTabChild = ErrorStateView(
        error: profileState.error!,
        onRetry: () => ref.read(riderProfileControllerProvider.notifier).load(),
      );
    } else if (profileState.needsOnboarding) {
      primaryTabChild = const RiderOnboardingPage(embedded: true);
    } else {
      primaryTabChild = const RiderTripsPage();
    }

    return PopupModalHost(
      child: Scaffold(
      appBar: AppBar(
        title: Text('TailorFit Rider — ${current.$1}'),
        actions: [
          const NotificationBellButton(),
          IconButton(
            tooltip: 'Sign out',
            icon: const Icon(Icons.logout, color: AppColors.champagne),
            onPressed: () => ref.read(authControllerProvider.notifier).logout(),
          ),
        ],
      ),
      body: IndexedStack(
        index: _tabIndex,
        children: [
          ExcludeFocus(
            excluding: _tabIndex != 0,
            child: primaryTabChild,
          ),
          ExcludeFocus(
            excluding: _tabIndex != 1,
            child: EarningsPage(
              showTotalsSummary: true,
              onOpenOrder: (_) {},
              onOpenPayout: (payout) {
                final tripId = payout.tripId;
                if (tripId != null && tripId.isNotEmpty) {
                  context.push('/rider/trips/$tripId');
                }
              },
            ),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 2,
            child: const ProfileSecuritySection(
              footer: RiderProfileSection(),
            ),
          ),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _tabIndex,
        onDestinationSelected: (i) => setState(() => _tabIndex = i),
        backgroundColor: AppColors.card,
        indicatorColor: AppColors.champagne.withValues(alpha: 0.35),
        destinations: _tabs
            .map(
              (t) => NavigationDestination(
                icon: Icon(t.$2, color: AppColors.muted),
                selectedIcon: Icon(t.$2, color: AppColors.oxblood),
                label: t.$1,
              ),
            )
            .toList(),
      ),
      ),
    );
  }
}
