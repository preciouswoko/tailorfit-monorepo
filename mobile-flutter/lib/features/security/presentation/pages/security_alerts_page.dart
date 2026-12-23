import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/security/biometric_login_store.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/entities/security_entities.dart';
import '../state/security_provider.dart';

class SecurityAlertsPage extends ConsumerStatefulWidget {
  const SecurityAlertsPage({super.key});

  @override
  ConsumerState<SecurityAlertsPage> createState() => _SecurityAlertsPageState();
}

class _SecurityAlertsPageState extends ConsumerState<SecurityAlertsPage> {
  bool _signingOutEverywhere = false;
  String? _actionError;

  Future<void> _confirmSignOutEverywhere() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text("This wasn't me?"),
        content: const Text(
          'This will immediately sign out every device on your account, including this one. You will be returned to the sign-in screen and should reset your password.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(
              'Sign Out Everywhere',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          ),
        ],
      ),
    );
    if (confirmed != true) return;

    setState(() {
      _signingOutEverywhere = true;
      _actionError = null;
    });
    try {
      await ref.read(securityRepositoryProvider).signOutEverywhere();
      final savedSignIns = ref.read(biometricLoginStoreProvider);
      await ref.read(authControllerProvider.notifier).clearLocalSession();
      unawaited(savedSignIns.clearAll());
    } on AppFailure catch (f) {
      if (mounted) {
        setState(() => _actionError = f.message);
      }
    } finally {
      if (mounted) {
        setState(() => _signingOutEverywhere = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final eventsAsync = ref.watch(securityEventsProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Security & Sign-In Alerts')),
      body: eventsAsync.when(
        loading: () =>
            const RingTLoadingView(message: 'Loading security activity...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(securityEventsProvider),
        ),
        data: (page) {
          return RefreshIndicator(
            color: AppColors.oxblood,
            onRefresh: () async {
              ref.invalidate(securityEventsProvider);
              await ref.read(securityEventsProvider.future);
            },
            child: ListView(
              padding: const EdgeInsets.all(20),
              children: [
                Container(
                  padding: const EdgeInsets.all(16),
                  decoration: BoxDecoration(
                    color: AppColors.card,
                    borderRadius: BorderRadius.circular(14),
                    border: Border.all(color: AppColors.border),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'See unfamiliar activity?',
                        style: AppTextStyles.heading(fontSize: 19),
                      ),
                      const SizedBox(height: 6),
                      Text(
                        'If you do not recognize a sign-in below, end every active session across all devices immediately.',
                        style: AppTextStyles.body(
                          fontSize: 13,
                          color: AppColors.muted,
                        ),
                      ),
                      const SizedBox(height: 14),
                      TailorFitPrimaryButton(
                        label: "This wasn't me",
                        isLoading: _signingOutEverywhere,
                        onPressed: _confirmSignOutEverywhere,
                      ),
                    ],
                  ),
                ),
                if (_actionError != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: _actionError!),
                ],
                const SizedBox(height: 20),
                Text(
                  'Recent sign-in activity',
                  style: AppTextStyles.heading(fontSize: 20),
                ),
                const SizedBox(height: 10),
                if (page.items.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Text(
                        'No recent security events.',
                        style: AppTextStyles.body(color: AppColors.muted),
                        textAlign: TextAlign.center,
                      ),
                    ),
                  )
                else
                  for (final event in page.items)
                    _SecurityEventCard(event: event),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _SecurityEventCard extends StatelessWidget {
  final SecurityEvent event;

  const _SecurityEventCard({required this.event});

  @override
  Widget build(BuildContext context) {
    final isAlert = const {
      'NewDevice',
      'NewCountry',
      'RepeatedFailedSignIns',
      'DormantAlert',
      'SignInFailed',
      'DeletionRequested',
    }.contains(event.type);

    final meta = [
      if (event.deviceLabel != null && event.deviceLabel!.isNotEmpty)
        event.deviceLabel!,
      if (event.country != null && event.country!.isNotEmpty) event.country!,
      if (event.ipAddress != null && event.ipAddress!.isNotEmpty)
        event.ipAddress!,
    ];

    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: ListTile(
        leading: CircleAvatar(
          backgroundColor: isAlert
              ? AppColors.error.withValues(alpha: 0.12)
              : AppColors.champagne.withValues(alpha: 0.28),
          child: Icon(
            isAlert ? Icons.shield_outlined : Icons.verified_user_outlined,
            color: isAlert ? AppColors.error : AppColors.oxblood,
            size: 20,
          ),
        ),
        title: Text(
          event.displayTitle,
          style: AppTextStyles.body(fontWeight: FontWeight.w600),
        ),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const SizedBox(height: 2),
            Text(
              _formatUtc(event.createdAtUtc),
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
            if (meta.isNotEmpty)
              Text(
                meta.join(' • '),
                style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
              ),
            if (event.detail != null && event.detail!.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  event.detail!,
                  style: AppTextStyles.body(fontSize: 12, color: AppColors.ink),
                ),
              ),
          ],
        ),
      ),
    );
  }

  static String _formatUtc(DateTime dt) {
    final local = dt.toLocal();
    final m = local.month.toString().padLeft(2, '0');
    final d = local.day.toString().padLeft(2, '0');
    final h = local.hour.toString().padLeft(2, '0');
    final min = local.minute.toString().padLeft(2, '0');
    return '${local.year}-$m-$d $h:$min';
  }
}
