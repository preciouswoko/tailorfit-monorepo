import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// Explicit NDPA informed consent card shown before the customer's first Quick Scan
/// (or whenever the body-scan policy version changes).
class BodyScanConsentView extends StatelessWidget {
  final bool submitting;
  final String? errorMessage;
  final VoidCallback onAccept;
  final VoidCallback onDecline;

  const BodyScanConsentView({
    super.key,
    required this.submitting,
    this.errorMessage,
    required this.onAccept,
    required this.onDecline,
  });

  @override
  Widget build(BuildContext context) {
    return SingleChildScrollView(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.all(20),
            decoration: BoxDecoration(
              color: AppColors.oxblood,
              borderRadius: BorderRadius.circular(18),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    const Icon(
                      Icons.verified_user_outlined,
                      color: AppColors.champagne,
                      size: 24,
                    ),
                    const SizedBox(width: 10),
                    Text(
                      'NDPA PRIVACY CONSENT',
                      style: AppTextStyles.label(
                        color: AppColors.champagne,
                        fontSize: 11,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Text(
                  'Quick Scan Photo Consent',
                  style: AppTextStyles.heading(
                    color: AppColors.ivory,
                    fontSize: 24,
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  'Policy version ${ConsentPolicies.bodyScanPolicyVersion}',
                  style: AppTextStyles.body(
                    color: AppColors.champagne,
                    fontSize: 13,
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(18),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    'How TailorFit handles your scan photos',
                    style: AppTextStyles.label(fontSize: 15),
                  ),
                  const SizedBox(height: 14),
                  const _ConsentPoint(
                    icon: Icons.camera_alt_outlined,
                    title: 'Used only to estimate measurements',
                    body:
                        'Your front and side photos are processed solely to estimate garment measurements. Results are always marked as estimates.',
                  ),
                  const SizedBox(height: 12),
                  const _ConsentPoint(
                    icon: Icons.phonelink_erase_outlined,
                    title: 'Never kept on your phone',
                    body:
                        'Captured photos are deleted from your device immediately after upload and are never saved to your photo gallery.',
                  ),
                  const SizedBox(height: 12),
                  const _ConsentPoint(
                    icon: Icons.auto_delete_outlined,
                    title: 'Private storage & 24-hour auto-delete',
                    body:
                        'Raw photos are uploaded via short-lived private links, never shared with tailors, and automatically deleted within 24 hours.',
                  ),
                  const SizedBox(height: 12),
                  const _ConsentPoint(
                    icon: Icons.delete_forever_outlined,
                    title: 'Withdraw or erase anytime',
                    body:
                        'Under the Nigeria Data Protection Act (NDPA), you can withdraw consent or erase your scan history and photos at any time.',
                  ),
                ],
              ),
            ),
          ),
          if (errorMessage != null) ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppColors.error.withValues(alpha: 0.1),
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: AppColors.error),
              ),
              child: Text(
                errorMessage!,
                style: AppTextStyles.body(
                  color: AppColors.error,
                  fontSize: 13,
                ),
              ),
            ),
          ],
          const SizedBox(height: 20),
          ElevatedButton(
            onPressed: submitting ? null : onAccept,
            child: Text(
              submitting ? 'Recording consent…' : 'I Consent to Quick Scan',
            ),
          ),
          const SizedBox(height: 10),
          OutlinedButton(
            onPressed: submitting ? null : onDecline,
            child: const Text('Not Now — Enter Manually'),
          ),
        ],
      ),
    );
  }
}

class _ConsentPoint extends StatelessWidget {
  final IconData icon;
  final String title;
  final String body;

  const _ConsentPoint({
    required this.icon,
    required this.title,
    required this.body,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(icon, size: 20, color: AppColors.oxblood),
        const SizedBox(width: 12),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(title, style: AppTextStyles.label(fontSize: 13)),
              const SizedBox(height: 2),
              Text(
                body,
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.muted,
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }
}
