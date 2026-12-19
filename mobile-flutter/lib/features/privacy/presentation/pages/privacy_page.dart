import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../auth/domain/entities/user_role.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../measure/presentation/state/measure_providers.dart';
import '../../../measure/presentation/widgets/scan_privacy_controls_card.dart';
import '../../domain/entities/privacy_consent.dart';
import '../state/privacy_provider.dart';

/// One Privacy screen for the NDPA rights the backend already supports.
class PrivacyPage extends ConsumerStatefulWidget {
  const PrivacyPage({super.key});

  @override
  ConsumerState<PrivacyPage> createState() => _PrivacyPageState();
}

class _PrivacyPageState extends ConsumerState<PrivacyPage> {
  String? _withdrawingPurpose;

  Future<void> _confirmWithdraw(PrivacyConsent consent) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Withdraw ${consent.displayPurpose} consent?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          'Quick Scan will stop working and ask for your consent again before the next scan. Your existing measurement sets stay intact.',
          style: AppTextStyles.body(fontSize: 14),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            key: const Key('confirm_withdraw_consent'),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(
              'Withdraw Consent',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() => _withdrawingPurpose = consent.purpose);
    try {
      await ref
          .read(privacyRepositoryProvider)
          .withdrawConsent(consent.purpose);
      if (!mounted) return;
      ref.invalidate(myConsentsProvider);
      ref.invalidate(hasBodyScanConsentProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Consent withdrawn.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _withdrawingPurpose = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final role = ref.watch(authControllerProvider).session?.role;
    final isCustomer = role == UserRole.customer;
    final consentsAsync = ref.watch(myConsentsProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Privacy & Data')),
      body: RefreshIndicator(
        color: AppColors.oxblood,
        onRefresh: () async {
          ref.invalidate(myConsentsProvider);
          ref.invalidate(hasBodyScanConsentProvider);
          await ref.read(myConsentsProvider.future);
        },
        child: consentsAsync.when(
          loading: () => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: const [
              SizedBox(height: 120),
              RingTLoadingView(message: 'Loading your privacy settings...'),
            ],
          ),
          error: (error, _) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              const SizedBox(height: 80),
              ErrorStateView(
                error: error,
                onRetry: () => ref.invalidate(myConsentsProvider),
              ),
            ],
          ),
          data: (consents) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.all(20),
            children: [
              Text(
                'Your privacy rights',
                style: AppTextStyles.heading(fontSize: 22),
              ),
              const SizedBox(height: 6),
              Text(
                'Under the Nigeria Data Protection Act you can see what we hold, withdraw consent, erase your scan data and delete your account at any time.',
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.muted,
                ),
              ),
              const SizedBox(height: 20),
              Text('Consents', style: AppTextStyles.heading(fontSize: 18)),
              const SizedBox(height: 8),
              Card(
                child: Column(
                  children: [
                    for (var i = 0; i < PrivacyPurposes.all.length; i++) ...[
                      if (i > 0) const Divider(height: 1),
                      _ConsentTile(
                        purpose: PrivacyPurposes.all[i],
                        consent: _consentFor(
                          consents,
                          PrivacyPurposes.all[i],
                        ),
                        isBusy: _withdrawingPurpose != null,
                        isWithdrawing:
                            _withdrawingPurpose == PrivacyPurposes.all[i],
                        onWithdraw: _confirmWithdraw,
                      ),
                    ],
                  ],
                ),
              ),
              if (isCustomer) ...[
                const SizedBox(height: 20),
                Text('Scan data', style: AppTextStyles.heading(fontSize: 18)),
                const SizedBox(height: 8),
                const ScanPrivacyControlsCard(),
              ],
              const SizedBox(height: 20),
              Text('Data rights', style: AppTextStyles.heading(fontSize: 18)),
              const SizedBox(height: 8),
              Card(
                child: Column(
                  children: [
                    const ListTile(
                      enabled: false,
                      leading: Icon(
                        Icons.download_outlined,
                        color: AppColors.muted,
                      ),
                      title: Text('Export my data'),
                      subtitle: Text(
                        'Coming soon. Until then, contact support for a copy of your data.',
                      ),
                    ),
                    const Divider(height: 1),
                    ListTile(
                      key: const Key('delete_account_tile'),
                      leading: const Icon(
                        Icons.person_off_outlined,
                        color: AppColors.error,
                      ),
                      title: const Text('Delete my account'),
                      subtitle: const Text(
                        'Erase your account and personal data, after a short waiting period.',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () =>
                          context.push('/profile/privacy/delete-account'),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  static PrivacyConsent? _consentFor(
    List<PrivacyConsent> consents,
    String purpose,
  ) {
    for (final consent in consents) {
      if (consent.purpose == purpose) return consent;
    }
    return null;
  }
}

class _ConsentTile extends StatelessWidget {
  final String purpose;
  final PrivacyConsent? consent;
  final bool isBusy;
  final bool isWithdrawing;
  final ValueChanged<PrivacyConsent> onWithdraw;

  const _ConsentTile({
    required this.purpose,
    required this.consent,
    required this.isBusy,
    required this.isWithdrawing,
    required this.onWithdraw,
  });

  @override
  Widget build(BuildContext context) {
    final granted = consent != null;

    return ListTile(
      leading: Icon(
        granted ? Icons.check_circle_outline : Icons.remove_circle_outline,
        color: granted ? AppColors.success : AppColors.muted,
      ),
      title: Text(PrivacyPurposes.label(purpose)),
      subtitle: Text(
        granted
            ? 'Granted · policy ${consent!.policyVersion} · ${_formatDate(consent!.grantedAtUtc)}'
            : 'Not granted',
      ),
      trailing: granted
          ? TextButton(
              key: Key('withdraw_$purpose'),
              onPressed: isBusy ? null : () => onWithdraw(consent!),
              child: Text(isWithdrawing ? 'Withdrawing…' : 'Withdraw'),
            )
          : null,
    );
  }

  static String _formatDate(DateTime value) {
    const months = [
      'Jan',
      'Feb',
      'Mar',
      'Apr',
      'May',
      'Jun',
      'Jul',
      'Aug',
      'Sep',
      'Oct',
      'Nov',
      'Dec',
    ];
    final local = value.toLocal();
    return '${local.day} ${months[local.month - 1]} ${local.year}';
  }
}
