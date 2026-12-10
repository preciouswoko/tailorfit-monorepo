import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../browse/presentation/pages/customer_home_page.dart';
import '../../../browse/presentation/pages/market_page.dart';
import '../../../measure/presentation/pages/measure_tab_page.dart';
import '../../../measure/presentation/widgets/scan_privacy_controls_card.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';

class CustomerShellPage extends ConsumerStatefulWidget {
  const CustomerShellPage({super.key});

  @override
  ConsumerState<CustomerShellPage> createState() => _CustomerShellPageState();
}

class _CustomerShellPageState extends ConsumerState<CustomerShellPage> {
  int _tabIndex = 0;

  static const _tabs = [
    ('Home', Icons.home_outlined),
    ('Measure', Icons.straighten_rounded),
    ('Market', Icons.storefront_outlined),
    ('Orders', Icons.receipt_long_outlined),
    ('Profile', Icons.person_outline),
  ];

  @override
  Widget build(BuildContext context) {
    final email = ref.watch(authControllerProvider).session?.email ?? '';
    final current = _tabs[_tabIndex];

    return Scaffold(
      appBar: AppBar(
        title: Text('TailorFit — ${current.$1}'),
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
            child: CustomerHomePage(
              onOpenMarket: () => setState(() => _tabIndex = 2),
            ),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 1,
            child: const MeasureTabPage(),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 2,
            child: const MarketPage(),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 3,
            child: _PlaceholderTab(
              icon: Icons.receipt_long_outlined,
              title: 'Customer Orders',
              email: email,
            ),
          ),
          ExcludeFocus(
            excluding: _tabIndex != 4,
            child: const ProfileSecuritySection(
              footer: ScanPrivacyControlsCard(),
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

class _PlaceholderTab extends StatelessWidget {
  final IconData icon;
  final String title;
  final String email;

  const _PlaceholderTab({
    required this.icon,
    required this.title,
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
            Text(
              title,
              style: AppTextStyles.heading(fontSize: 24),
            ),
            const SizedBox(height: 8),
            Text(
              'Signed in as $email',
              style: AppTextStyles.body(color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}
