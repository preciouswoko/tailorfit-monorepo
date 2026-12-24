import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/observability/debug_crash_diagnostics_tile.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../browse/presentation/pages/customer_home_page.dart';
import '../../../browse/presentation/pages/market_page.dart';
import '../../../cart/presentation/widgets/cart_icon_button.dart';
import '../../../compliance/presentation/state/customer_kyc_provider.dart';
import '../../../customer_orders/presentation/pages/customer_orders_page.dart';
import '../../../customer_orders/presentation/state/customer_orders_list_provider.dart';
import '../../../measure/presentation/pages/measure_tab_page.dart';
import '../../../measure/presentation/widgets/scan_privacy_controls_card.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';
import '../../../popups/presentation/widgets/popup_modal_host.dart';
import '../../../premium/presentation/state/premium_providers.dart';
import '../../../security/domain/services/notification_route_resolver.dart';

class CustomerShellPage extends ConsumerStatefulWidget {
  final String? initialTab;

  const CustomerShellPage({
    super.key,
    this.initialTab,
  });

  @override
  ConsumerState<CustomerShellPage> createState() => _CustomerShellPageState();
}

class _CustomerShellPageState extends ConsumerState<CustomerShellPage>
    with WidgetsBindingObserver {
  late int _tabIndex;
  StreamSubscription<RemoteMessage>? _fcmMessageSub;
  final Set<String> _seenNotificationIds = <String>{};
  final FocusNode _marketSearchFocus = FocusNode();

  static const _tabs = [
    ('Home', Icons.home_outlined),
    ('Measure', Icons.straighten_rounded),
    ('Market', Icons.storefront_outlined),
    ('Orders', Icons.receipt_long_outlined),
    ('Profile', Icons.person_outline),
  ];

  static int _tabIndexFromQuery(String? tab) => switch (tab?.toLowerCase()) {
        'measure' => 1,
        'market' => 2,
        'orders' => 3,
        'profile' => 4,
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
  }

  @override
  void didUpdateWidget(covariant CustomerShellPage oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.initialTab != oldWidget.initialTab &&
        widget.initialTab != null) {
      setState(() => _tabIndex = _tabIndexFromQuery(widget.initialTab));
    }
  }

  void _attachPushListener() {
    try {
      _fcmMessageSub = FirebaseMessaging.onMessage.listen((message) {
        if (!mounted) return;
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        final notificationOrderId =
            (message.data['orderId'] ?? message.data['OrderId'])?.toString();
        final role = ref.read(authControllerProvider).session?.role;
        if (shouldRefreshCustomerOrderForNotification(
          role: role,
          title: title,
          notificationOrderId: notificationOrderId,
        )) {
          ref
              .read(customerOrdersListControllerProvider.notifier)
              .refresh(silent: true);
        }
        if (NotificationRouteResolver.isCustomerPremiumRefreshTitle(
          title,
          role,
        )) {
          ref.read(premiumStatusProvider.notifier).refresh(silent: true);
          ref.read(scanQuotaProvider.notifier).refresh(silent: true);
        }
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) {
      ref
          .read(customerOrdersListControllerProvider.notifier)
          .refresh(silent: true);
      ref.read(premiumStatusProvider.notifier).refresh(silent: true);
      ref.read(scanQuotaProvider.notifier).refresh(silent: true);
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _fcmMessageSub?.cancel();
    _marketSearchFocus.dispose();
    super.dispose();
  }

  void _openMarket() => setState(() => _tabIndex = 2);

  void _openMarketSearch() {
    _openMarket();
    // The search box only accepts focus once the market tab is showing.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _marketSearchFocus.requestFocus();
    });
  }

  void _handleNotificationsUpdate(NotificationsState next) {
    final role = ref.read(authControllerProvider).session?.role;
    var shouldRefreshOrders = false;
    var shouldRefreshPremium = false;
    for (final item in next.items) {
      final isNew = _seenNotificationIds.add(item.id);
      if (!isNew) continue;
      if (shouldRefreshCustomerOrderForNotification(
        role: role,
        title: item.title,
        notificationOrderId: item.orderId,
      )) {
        shouldRefreshOrders = true;
      }
      if (NotificationRouteResolver.isCustomerPremiumRefreshTitle(
        item.title,
        role,
      )) {
        shouldRefreshPremium = true;
      }
    }
    if (shouldRefreshOrders) {
      ref
          .read(customerOrdersListControllerProvider.notifier)
          .refresh(silent: true);
    }
    if (shouldRefreshPremium) {
      ref.read(premiumStatusProvider.notifier).refresh(silent: true);
      ref.read(scanQuotaProvider.notifier).refresh(silent: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NotificationsState>(
      notificationsControllerProvider,
      (_, next) => _handleNotificationsUpdate(next),
    );

    final current = _tabs[_tabIndex];

    return PopupModalHost(
      child: Scaffold(
      appBar: AppBar(
        title: Text('TailorFit — ${current.$1}'),
        actions: [
          const CartIconButton(),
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
            child: CustomerHomePage(
              onOpenMarket: _openMarket,
              onSearch: _openMarketSearch,
            ),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 1,
            child: const MeasureTabPage(),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 2,
            child: MarketPage(searchFocusNode: _marketSearchFocus),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 3,
            child: CustomerOrdersPage(onOpenMarket: _openMarket),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 4,
            child: const ProfileSecuritySection(
              footer: _CustomerProfileFooter(),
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

class _CustomerProfileFooter extends ConsumerWidget {
  const _CustomerProfileFooter();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final premiumAsync = ref.watch(premiumStatusProvider);
    final premiumSubtitle = premiumAsync.when(
      data: (sub) => sub.profileSubtitle,
      loading: () => 'Checking membership status...',
      error: (_, __) => 'Manage TailorFit Premium',
    );
    final kycAsync = ref.watch(customerKycProvider);
    final kycSubtitle = kycAsync.when(
      data: (kyc) =>
          kyc?.profileSubtitle ?? 'Optional — verify your government ID',
      loading: () => 'Checking verification status...',
      error: (_, __) => 'Verify your identity',
    );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Card(
          child: ListTile(
            key: const Key('profile_kyc_tile'),
            leading: const Icon(
              Icons.verified_user_outlined,
              color: AppColors.oxblood,
            ),
            title: Text(
              'Identity Verification (KYC)',
              style: AppTextStyles.label(fontSize: 15),
            ),
            subtitle: Text(
              kycSubtitle,
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            trailing: const Icon(Icons.chevron_right, color: AppColors.muted),
            onTap: () => context.push('/customer/kyc'),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            key: const Key('profile_premium_tile'),
            leading: const Icon(
              Icons.workspace_premium_rounded,
              color: AppColors.gold,
            ),
            title: Text(
              'TailorFit Premium',
              style: AppTextStyles.label(fontSize: 15),
            ),
            subtitle: Text(
              premiumSubtitle,
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            trailing: const Icon(Icons.chevron_right, color: AppColors.muted),
            onTap: () => context.push('/customer/premium'),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            key: const Key('profile_delivery_code_tile'),
            leading: const Icon(Icons.pin_outlined, color: AppColors.oxblood),
            title: Text(
              'Delivery code',
              style: AppTextStyles.label(fontSize: 15),
            ),
            subtitle: Text(
              'Choose whether riders and your tailor need your 4-digit code at handover.',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            trailing: const Icon(Icons.chevron_right, color: AppColors.muted),
            onTap: () => context.push('/customer/delivery-code'),
          ),
        ),
        const SizedBox(height: 12),
        const ScanPrivacyControlsCard(),
        const DebugCrashDiagnosticsTile(),
      ],
    );
  }
}
