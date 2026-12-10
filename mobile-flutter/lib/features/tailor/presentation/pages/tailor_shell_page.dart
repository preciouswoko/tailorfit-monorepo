import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';
import '../../../tailor_studio/domain/entities/tailor_studio_entities.dart';
import '../../../tailor_studio/presentation/pages/tailor_catalogue_page.dart';
import '../../../tailor_studio/presentation/pages/tailor_studio_home_page.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../../tailor_studio/presentation/widgets/verification_status_banner.dart';

class TailorShellPage extends ConsumerStatefulWidget {
  const TailorShellPage({super.key});

  @override
  ConsumerState<TailorShellPage> createState() => _TailorShellPageState();
}

class _TailorShellPageState extends ConsumerState<TailorShellPage>
    with WidgetsBindingObserver {
  int _tabIndex = 0;
  StreamSubscription<RemoteMessage>? _fcmMessageSub;
  String? _lastSeenVerificationNotificationId;

  static const _tabs = [
    ('Atelier', Icons.dashboard_outlined),
    ('Orders', Icons.checkroom_outlined),
    ('Catalogue', Icons.collections_outlined),
    ('Payouts', Icons.account_balance_wallet_outlined),
    ('Profile', Icons.person_outline),
  ];

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _attachPushListener();
  }

  void _attachPushListener() {
    try {
      _fcmMessageSub = FirebaseMessaging.onMessage.listen((message) {
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        if (TailorVerificationNotifications.isVerificationTitle(title) &&
            mounted) {
          ref.invalidate(tailorProfileProvider);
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
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _fcmMessageSub?.cancel();
    super.dispose();
  }

  void _checkNotificationForVerification(NotificationsState next) {
    for (final item in next.items) {
      if (TailorVerificationNotifications.isVerificationTitle(item.title)) {
        if (_lastSeenVerificationNotificationId != item.id) {
          _lastSeenVerificationNotificationId = item.id;
          ref.invalidate(tailorProfileProvider);
        }
        break;
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NotificationsState>(
      notificationsControllerProvider,
      (_, next) => _checkNotificationForVerification(next),
    );

    final email = ref.watch(authControllerProvider).session?.email ?? '';
    final profileAsync = ref.watch(tailorProfileProvider);
    final current = _tabs[_tabIndex];

    return Scaffold(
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
                  child: _TailorPlaceholderTab(
                    icon: Icons.checkroom_outlined,
                    title: 'Tailor Orders',
                    subtitle:
                        'Incoming orders and production tracking arrive next.',
                    email: email,
                  ),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 2,
                  child: const TailorCataloguePage(),
                ),
                ExcludeFocus(
                  excluding: _tabIndex != 3,
                  child: _TailorPlaceholderTab(
                    icon: Icons.account_balance_wallet_outlined,
                    title: 'Tailor Payouts',
                    subtitle:
                        'Earnings history and payout bank accounts arrive next.',
                    email: email,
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
    );
  }
}

class _TailorPlaceholderTab extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final String email;

  const _TailorPlaceholderTab({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.email,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(icon, size: 52, color: AppColors.oxblood),
            const SizedBox(height: 16),
            Text(title, style: AppTextStyles.heading(fontSize: 24)),
            const SizedBox(height: 8),
            Text(
              subtitle,
              style: AppTextStyles.body(color: AppColors.muted),
              textAlign: TextAlign.center,
            ),
            if (email.isNotEmpty) ...[
              const SizedBox(height: 8),
              Text(
                'Signed in as $email',
                style: AppTextStyles.body(
                  color: AppColors.muted,
                  fontSize: 12.5,
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
