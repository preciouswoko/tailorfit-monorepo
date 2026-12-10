import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/tailor_studio_entities.dart';

/// Always-visible verification status banner at the top of Tailor Studio.
class VerificationStatusBanner extends StatelessWidget {
  final TailorProfile? profile;
  final VoidCallback? onOpenOnboarding;
  final VoidCallback? onOpenKyc;

  const VerificationStatusBanner({
    super.key,
    required this.profile,
    this.onOpenOnboarding,
    this.onOpenKyc,
  });

  @override
  Widget build(BuildContext context) {
    final current = profile;
    if (current == null) {
      return _BannerContainer(
        background: AppColors.oxblood,
        borderColor: AppColors.champagne.withValues(alpha: 0.4),
        icon: Icons.storefront_outlined,
        iconColor: AppColors.champagne,
        title: 'Complete your Atelier setup',
        titleColor: AppColors.ivory,
        body:
            'Finish your business profile and upload KYC documents so customers can discover you.',
        bodyColor: AppColors.ivory.withValues(alpha: 0.9),
        actionLabel: onOpenOnboarding != null ? 'Start Onboarding' : null,
        actionColor: AppColors.champagne,
        actionForeground: AppColors.oxblood,
        onAction: onOpenOnboarding,
      );
    }

    switch (current.status) {
      case VerificationStatus.draft:
        return _BannerContainer(
          background: AppColors.oxblood,
          borderColor: AppColors.champagne.withValues(alpha: 0.4),
          icon: Icons.edit_document,
          iconColor: AppColors.champagne,
          title: 'Draft profile',
          titleColor: AppColors.ivory,
          body: 'Finish your profile and documents, then submit for review.',
          bodyColor: AppColors.ivory.withValues(alpha: 0.9),
          actionLabel: onOpenKyc != null ? 'KYC & Submit' : null,
          actionColor: AppColors.champagne,
          actionForeground: AppColors.oxblood,
          onAction: onOpenKyc,
        );

      case VerificationStatus.pending:
        final submitted = current.submittedAtUtc;
        final submittedText = submitted != null
            ? 'Submitted ${_formatUtc(submitted)}.'
            : 'Your documents are with our verification team.';
        return _BannerContainer(
          background: const Color(0xFFFFF8EC),
          borderColor: AppColors.gold,
          icon: Icons.hourglass_top_rounded,
          iconColor: AppColors.gold,
          title: 'Under review.',
          titleColor: AppColors.oxblood,
          body: submittedText,
          bodyColor: AppColors.ink,
        );

      case VerificationStatus.verified:
        return const _BannerContainer(
          background: Color(0xFFEDF7F0),
          borderColor: AppColors.success,
          icon: Icons.verified_rounded,
          iconColor: AppColors.success,
          title: 'Verified',
          titleColor: AppColors.success,
          body: 'Verified. Customers can see you and your published designs.',
          bodyColor: AppColors.ink,
        );

      case VerificationStatus.rejected:
        final reason = current.rejectionReason?.trim();
        return _BannerContainer(
          background: const Color(0xFFFDEEEE),
          borderColor: AppColors.error,
          icon: Icons.error_outline_rounded,
          iconColor: AppColors.error,
          title: 'Verification needs changes',
          titleColor: AppColors.error,
          body: (reason != null && reason.isNotEmpty)
              ? reason
              : 'Your KYC submission was not approved. Please review your details and documents.',
          bodyColor: AppColors.ink,
          actionLabel: onOpenKyc != null ? 'Fix and resubmit' : null,
          actionColor: AppColors.error,
          actionForeground: Colors.white,
          onAction: onOpenKyc,
        );
    }
  }

  static String _formatUtc(DateTime utc) {
    final local = utc.toLocal();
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
    final h = local.hour.toString().padLeft(2, '0');
    final m = local.minute.toString().padLeft(2, '0');
    return '${local.day} ${months[local.month - 1]} ${local.year}, $h:$m';
  }
}

class _BannerContainer extends StatelessWidget {
  final Color background;
  final Color borderColor;
  final IconData icon;
  final Color iconColor;
  final String title;
  final Color titleColor;
  final String body;
  final Color bodyColor;
  final String? actionLabel;
  final Color? actionColor;
  final Color? actionForeground;
  final VoidCallback? onAction;

  const _BannerContainer({
    required this.background,
    required this.borderColor,
    required this.icon,
    required this.iconColor,
    required this.title,
    required this.titleColor,
    required this.body,
    required this.bodyColor,
    this.actionLabel,
    this.actionColor,
    this.actionForeground,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
      decoration: BoxDecoration(
        color: background,
        border: Border(
          bottom: BorderSide(color: borderColor, width: 1.2),
        ),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(
            padding: const EdgeInsets.only(top: 2),
            child: Icon(icon, color: iconColor, size: 22),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  title,
                  style: AppTextStyles.label(
                    color: titleColor,
                    fontSize: 13.5,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  body,
                  style: AppTextStyles.body(
                    color: bodyColor,
                    fontSize: 12.5,
                  ),
                ),
                if (actionLabel != null && onAction != null) ...[
                  const SizedBox(height: 8),
                  FilledButton(
                    key: const Key('verification_banner_action'),
                    style: FilledButton.styleFrom(
                      backgroundColor: actionColor,
                      foregroundColor: actionForeground,
                      minimumSize: const Size(0, 34),
                      padding: const EdgeInsets.symmetric(
                        horizontal: 14,
                        vertical: 6,
                      ),
                    ),
                    onPressed: onAction,
                    child: Text(actionLabel!),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}
