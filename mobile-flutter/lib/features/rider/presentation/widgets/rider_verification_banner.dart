import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/rider_entities.dart';

/// Displays the rider's current verification status (`Draft`, `Pending`,
/// `Verified`, or `Rejected` with reason and "Fix and resubmit").
class RiderVerificationBanner extends StatelessWidget {
  final RiderProfile? profile;
  final VoidCallback? onOpenOnboarding;

  const RiderVerificationBanner({
    super.key,
    required this.profile,
    this.onOpenOnboarding,
  });

  @override
  Widget build(BuildContext context) {
    if (profile == null) {
      return _BannerShell(
        key: const Key('rider_status_banner_uncreated'),
        icon: Icons.two_wheeler_outlined,
        accent: AppColors.oxblood,
        background: AppColors.champagne.withValues(alpha: 0.25),
        title: 'Complete your rider profile',
        body:
            'Add your vehicle, driving licence, and photos so TailorFit can verify your account.',
        actionLabel: onOpenOnboarding != null ? 'Start onboarding' : null,
        onAction: onOpenOnboarding,
      );
    }

    final p = profile!;
    return switch (p.status) {
      RiderVerificationStatus.draft => _BannerShell(
          key: const Key('rider_status_banner_draft'),
          icon: Icons.edit_document,
          accent: AppColors.oxblood,
          background: AppColors.champagne.withValues(alpha: 0.25),
          title: 'Profile draft — submit for review',
          body: p.missingDocuments.isEmpty
              ? 'Your documents are uploaded. Submit your profile for KYC review to go online.'
              : 'Upload your driving licence and vehicle photo (showing the plate), then submit for review.',
          actionLabel: onOpenOnboarding != null ? 'Continue setup' : null,
          onAction: onOpenOnboarding,
        ),
      RiderVerificationStatus.pending => _BannerShell(
          key: const Key('rider_status_banner_pending'),
          icon: Icons.hourglass_top_rounded,
          accent: AppColors.gold,
          background: AppColors.champagne.withValues(alpha: 0.25),
          title: 'Under review',
          body: p.submittedAtUtc != null
              ? 'Submitted on ${_formatDateTime(p.submittedAtUtc!.toLocal())}. We will notify you once verified.'
              : 'Your documents are under review. We will notify you once verified.',
        ),
      RiderVerificationStatus.verified => _BannerShell(
          key: const Key('rider_status_banner_verified'),
          icon: Icons.verified_outlined,
          accent: AppColors.success,
          background: AppColors.success.withValues(alpha: 0.12),
          title: 'Verified rider',
          body: p.isLicenceExpired
              ? 'Your driving licence has expired. Update it before going online.'
              : '${p.vehicleType.label} • ${p.plateNumber} • ${p.city}, ${p.countryCode}',
          actionLabel: p.isLicenceExpired && onOpenOnboarding != null
              ? 'Update licence'
              : null,
          onAction: onOpenOnboarding,
        ),
      RiderVerificationStatus.rejected => _BannerShell(
          key: const Key('rider_status_banner_rejected'),
          icon: Icons.error_outline_rounded,
          accent: AppColors.error,
          background: AppColors.errorSurface,
          title: 'Verification rejected',
          body: (p.rejectionReason?.trim().isNotEmpty == true)
              ? p.rejectionReason!.trim()
              : 'Please review your vehicle details and photos and resubmit.',
          actionLabel: onOpenOnboarding != null ? 'Fix and resubmit' : null,
          actionKey: const Key('rider_fix_and_resubmit_button'),
          onAction: onOpenOnboarding,
        ),
    };
  }
}

class _BannerShell extends StatelessWidget {
  final IconData icon;
  final Color accent;
  final Color background;
  final String title;
  final String body;
  final String? actionLabel;
  final Key? actionKey;
  final VoidCallback? onAction;

  const _BannerShell({
    super.key,
    required this.icon,
    required this.accent,
    required this.background,
    required this.title,
    required this.body,
    this.actionLabel,
    this.actionKey,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: accent.withValues(alpha: 0.45)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(icon, size: 20, color: accent),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      style: AppTextStyles.label(fontSize: 14.5, color: accent),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      body,
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.ink,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: 10),
            FilledButton(
              key: actionKey,
              style: FilledButton.styleFrom(
                backgroundColor: accent,
                foregroundColor: AppColors.ivory,
              ),
              onPressed: onAction,
              child: Text(actionLabel!),
            ),
          ],
        ],
      ),
    );
  }
}

String _formatDateTime(DateTime date) {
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
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${date.day} ${months[date.month - 1]} ${date.year}, $hh:$mm';
}
