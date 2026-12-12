import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../privacy/presentation/state/privacy_provider.dart';
import '../state/measure_providers.dart';

/// NDPA privacy controls for Quick Scan data:
/// - Always-accessible "Delete My Scan Data" (`DELETE /api/scans/me`)
/// - "Withdraw Scan Consent" (`DELETE /api/users/me/consents/BodyScanProcessing`) when consent is active.
/// Shown in both the Customer Profile screen and the Measure tab.
class ScanPrivacyControlsCard extends ConsumerStatefulWidget {
  const ScanPrivacyControlsCard({super.key});

  @override
  ConsumerState<ScanPrivacyControlsCard> createState() =>
      _ScanPrivacyControlsCardState();
}

class _ScanPrivacyControlsCardState
    extends ConsumerState<ScanPrivacyControlsCard> {
  bool _deletingScans = false;
  bool _withdrawingConsent = false;

  Future<void> _confirmDeleteScanData() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Delete My Scan Data?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          'This permanently erases all of your Quick Scan records and any uploaded scan photos under the NDPA right to erasure. Your saved measurement sets remain intact.',
          style: AppTextStyles.body(fontSize: 14),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Delete Scan Data'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() => _deletingScans = true);
    try {
      final deleted = await ref.read(scanRepositoryProvider).deleteMyScanData();
      if (!mounted) return;
      ref.invalidate(myScansProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Deleted ${deleted.deletedScans} scan(s) and ${deleted.deletedPhotos} photo(s).',
          ),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _deletingScans = false);
    }
  }

  Future<void> _confirmWithdrawConsent() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Withdraw Quick Scan Consent?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          'Withdrawing consent stops future Quick Scans until you consent again. Your existing measurement sets will not be removed.',
          style: AppTextStyles.body(fontSize: 14),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.oxblood,
              foregroundColor: AppColors.champagne,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Withdraw Consent'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() => _withdrawingConsent = true);
    try {
      await ref.read(scanRepositoryProvider).withdrawBodyScanConsent();
      if (!mounted) return;
      ref.invalidate(hasBodyScanConsentProvider);
      ref.invalidate(myConsentsProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Quick Scan consent withdrawn.'),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _withdrawingConsent = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final consentAsync = ref.watch(hasBodyScanConsentProvider);
    final hasConsent = consentAsync.valueOrNull ?? false;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.privacy_tip_outlined,
                  color: AppColors.oxblood,
                  size: 20,
                ),
                const SizedBox(width: 8),
                Text(
                  'Body-Scan Privacy (NDPA)',
                  style: AppTextStyles.heading(fontSize: 17),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              'Manage your Quick Scan consent or erase scan records and uploaded photos at any time.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            Wrap(
              spacing: 10,
              runSpacing: 8,
              children: [
                OutlinedButton.icon(
                  key: const Key('delete_my_scan_data_button'),
                  style: OutlinedButton.styleFrom(
                    foregroundColor: AppColors.error,
                    side: const BorderSide(color: AppColors.error),
                  ),
                  onPressed: _deletingScans ? null : _confirmDeleteScanData,
                  icon: const Icon(Icons.delete_forever_outlined, size: 18),
                  label: Text(
                    _deletingScans ? 'Deleting…' : 'Delete My Scan Data',
                  ),
                ),
                if (hasConsent)
                  OutlinedButton.icon(
                    key: const Key('withdraw_scan_consent_button'),
                    onPressed:
                        _withdrawingConsent ? null : _confirmWithdrawConsent,
                    icon: const Icon(Icons.remove_circle_outline, size: 18),
                    label: Text(
                      _withdrawingConsent
                          ? 'Withdrawing…'
                          : 'Withdraw Scan Consent',
                    ),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
