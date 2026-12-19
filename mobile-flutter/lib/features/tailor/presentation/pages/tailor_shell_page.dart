import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../earnings/presentation/pages/earnings_page.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';
import '../../../popups/presentation/widgets/popup_modal_host.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../../tailor_orders/presentation/pages/tailor_orders_page.dart';
import '../../../tailor_orders/presentation/state/tailor_orders_providers.dart';
import '../../../tailor_studio/domain/entities/tailor_studio_entities.dart';
import '../../../tailor_studio/presentation/pages/tailor_catalogue_page.dart';
import '../../../tailor_studio/presentation/pages/tailor_studio_home_page.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../../tailor_studio/presentation/widgets/verification_status_banner.dart';

class TailorShellPage extends ConsumerStatefulWidget {
  final String? initialTab;
  final String? initialOrdersSegment;

  const TailorShellPage({
    super.key,
    this.initialTab,
    this.initialOrdersSegment,
  });

  @override
  ConsumerState<TailorShellPage> createState() => _TailorShellPageState();
}

class _TailorShellPageState extends ConsumerState<TailorShellPage>
    with WidgetsBindingObserver {
  late int _tabIndex;
  StreamSubscription<RemoteMessage>? _fcmMessageSub;
  String? _lastSeenVerificationNotificationId;
  String? _lastSeenOrderNotificationId;

  static const _tabs = [
    ('Atelier', Icons.dashboard_outlined),
    ('Orders', Icons.checkroom_outlined),
    ('Catalogue', Icons.collections_outlined),
    ('Earnings', Icons.account_balance_wallet_outlined),
    ('Profile', Icons.person_outline),
  ];

  static int _tabIndexFromQuery(String? tab) => switch (tab?.toLowerCase()) {
        'orders' => 1,
        'catalogue' => 2,
        'earnings' || 'payouts' => 3,
        'profile' => 4,
        _ => 0,
      };

  @override
  void initState() {
    super.initState();
    _tabIndex = _tabIndexFromQuery(widget.initialTab);
    WidgetsBinding.instance.addObserver(this);
    _attachPushListener();
    _applyInitialSegment(widget.initialOrdersSegment);
  }

  @override
  void didUpdateWidget(covariant TailorShellPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.initialTab != oldWidget.initialTab &&
        widget.initialTab != null) {
      setState(() => _tabIndex = _tabIndexFromQuery(widget.initialTab));
    }
    if (widget.initialOrdersSegment != oldWidget.initialOrdersSegment &&
        widget.initialOrdersSegment != null) {
      _applyInitialSegment(widget.initialOrdersSegment);
    }
  }

  void _applyInitialSegment(String? segmentQuery) {
    final segment = TailorOrderSegment.fromQuery(segmentQuery);
    if (segment == null) return;
    Future.microtask(() {
      if (!mounted) return;
      ref
          .read(tailorOrdersQueueControllerProvider.notifier)
          .selectSegment(segment, forceRefresh: true);
    });
  }

  void _attachPushListener() {
    try {
      _fcmMessageSub = FirebaseMessaging.onMessage.listen((message) {
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        if (!mounted) return;
        if (TailorVerificationNotifications.isVerificationTitle(title)) {
          ref.invalidate(tailorProfileProvider);
        }
        final role = ref.read(authControllerProvider).session?.role;
        if (NotificationRouteResolver.isTailorOrderNotificationTitle(
          title,
          role,
        )) {
          ref
              .read(tailorOrdersQueueControllerProvider.notifier)
              .refresh(silent: true);
        }
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) {
      ref.invalidate(tailorProfileProvider);
      ref
          .read(tailorOrdersQueueControllerProvider.notifier)
          .refresh(silent: true);
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _fcmMessageSub?.cancel();
    super.dispose();
  }

  void _handleNotificationsUpdate(NotificationsState next) {
    for (final item in next.items) {
      if (TailorVerificationNotifications.isVerificationTitle(item.title)) {
        if (_lastSeenVerificationNotificationId != item.id) {
          _lastSeenVerificationNotificationId = item.id;
          ref.invalidate(tailorProfileProvider);
        }
        break;
      }
    }
    final role = ref.read(authControllerProvider).session?.role;
    for (final item in next.items) {
      if (NotificationRouteResolver.isTailorOrderNotificationTitle(
        item.title,
        role,
      )) {
        if (_lastSeenOrderNotificationId != item.id) {
          _lastSeenOrderNotificationId = item.id;
          ref
              .read(tailorOrdersQueueControllerProvider.notifier)
              .refresh(silent: true);
        }
        break;
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NotificationsState>(
      notificationsControllerProvider,
      (_, next) => _handleNotificationsUpdate(next),
    );

    final profileAsync = ref.watch(tailorProfileProvider);
    final current = _tabs[_tabIndex];

    return PopupModalHost(
      child: Scaffold(
      appBar: AppBar(
        title: Text('TailorFit Atelier — ${current.$1}'),
        actions: [
          const NotificationBellButton(),
          IconButton(
            tooltip: 'Sign out',
            icon: const Icon(Icons.logout, color: AppColors.champagne),
            onPressed: () => ref.read(authControllerProvider.notifier).logout(),
          ),
        ],
      ),
      body: Column(
        children: [
          profileAsync.when(
            data: (profile) => VerificationStatusBanner(
              profile: profile,
              onOpenOnboarding: () => context.push('/tailor/profile'),
              onOpenKyc: () => context.push('/tailor/kyc'),
            ),
            loading: () => const SizedBox.shrink(),
            error: (_, __) => const SizedBox.shrink(),
          ),
          Expanded(
            child: IndexedStack(
              index: _tabIndex,
              children: [
                ExcludeFocus(
                  excluding: _tabIndex != 0,
                  child: TailorStudioHomePage(
                    onOpenCatalogue: () => setState(() => _tabIndex = 2),
                  ),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 1,
                  child: const TailorOrdersPage(),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 2,
                  child: const TailorCataloguePage(),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 3,
                  child: EarningsPage(
                    showTailorDebt: true,
                    onOpenOrder: (orderId) =>
                        context.push('/tailor/orders/$orderId'),
                  ),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 4,
                  child: const ProfileSecuritySection(),
                ),
              ],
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
