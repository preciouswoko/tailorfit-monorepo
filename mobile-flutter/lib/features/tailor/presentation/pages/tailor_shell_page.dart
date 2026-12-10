import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/profile_security_section.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../notifications/presentation/widgets/notification_bell_button.dart';

class TailorShellPage extends ConsumerStatefulWidget {
  const TailorShellPage({super.key});

  @override
  ConsumerState<TailorShellPage> createState() => _TailorShellPageState();
}

class _TailorShellPageState extends ConsumerState<TailorShellPage> {
  int _tabIndex = 0;

  static const _tabs = [
    ('Atelier', Icons.dashboard_outlined),
    ('Orders', Icons.checkroom_outlined),
    ('Catalogue', Icons.collections_outlined),
    ('Payouts', Icons.account_balance_wallet_outlined),
    ('Profile', Icons.person_outline),
  ];

  @override
  Widget build(BuildContext context) {
    final email = ref.watch(authControllerProvider).session?.email ?? '';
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
      body: _tabIndex == 4
          ? const ProfileSecuritySection()
          : Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Icon(current.$2, size: 52, color: AppColors.oxblood),
                    const SizedBox(height: 16),
                    Text(
                      'Tailor ${current.$1}',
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
