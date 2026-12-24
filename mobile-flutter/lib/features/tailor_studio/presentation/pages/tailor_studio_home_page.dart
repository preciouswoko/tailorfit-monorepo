import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/fingerprint_reminder_card.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../popups/presentation/widgets/promo_banner_carousel.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';

class TailorStudioHomePage extends ConsumerWidget {
  final VoidCallback? onOpenCatalogue;

  const TailorStudioHomePage({super.key, this.onOpenCatalogue});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final profileAsync = ref.watch(tailorProfileProvider);

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () async {
        ref.invalidate(tailorProfileProvider);
        await ref.read(tailorProfileProvider.future);
      },
      child: profileAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading your Tailor Studio…',
        ),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(tailorProfileProvider),
        ),
        data: (profile) {
          if (profile == null) {
            return ListView(
              padding: const EdgeInsets.all(20),
              children: [
                const PromoBannerCarousel(
                  role: 'Tailor',
                  padding: EdgeInsets.only(bottom: 14),
                ),
                EmptyStateView(
                  icon: Icons.storefront_outlined,
                  title: 'Welcome to TailorFit Atelier',
                  message:
                      'Set up your business profile, add showcase photos, and upload your verification documents to appear to customers.',
                  actionLabel: 'Set Up Business Profile',
                  onAction: () => context.push('/tailor/profile'),
                ),
              ],
            );
          }

          return ListView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
            children: [
              const PromoBannerCarousel(
                role: 'Tailor',
                padding: EdgeInsets.only(bottom: 14),
              ),
              _StudioIdentityCard(
                profile: profile,
                onEdit: () => context.push('/tailor/profile', extra: profile),
              ),
              const SizedBox(height: 16),
              const FingerprintReminderCard(
                padding: EdgeInsets.only(bottom: 12),
              ),
              _StudioActionCard(
                icon: Icons.verified_user_outlined,
                title: 'KYC & Verification',
                subtitle: profile.missingKycDocuments.isEmpty
                    ? '${profile.kycDocuments.length} document(s) uploaded · Status: ${profile.status.label}'
                    : 'Missing: ${profile.missingKycDocuments.map((e) => e.displayName).join(', ')}',
                trailingLabel: profile.status.canEditKyc ? 'Manage' : 'View',
                onTap: () => context.push('/tailor/kyc'),
              ),
              const SizedBox(height: 12),
              _StudioActionCard(
                icon: Icons.photo_library_outlined,
                title: 'Showcase Photos',
                subtitle:
                    '${profile.photos.length} of ${TailorProfile.maxShowcasePhotos} workshop & lookbook photos',
                trailingLabel: 'Manage',
                onTap: () => context.push('/tailor/photos'),
              ),
              const SizedBox(height: 12),
              _StudioActionCard(
                icon: Icons.confirmation_number_outlined,
                title: 'Discount Codes',
                subtitle: 'Codes your customers can use on orders with you',
                trailingLabel: 'Manage',
                onTap: () => context.push('/tailor/vouchers'),
              ),
              const SizedBox(height: 12),
              if (onOpenCatalogue != null)
                _StudioActionCard(
                  icon: Icons.collections_outlined,
                  title: 'Design Catalogue',
                  subtitle:
                      'Create, price, and publish bespoke designs for customers',
                  trailingLabel: 'Open',
                  onTap: onOpenCatalogue!,
                ),
            ],
          );
        },
      ),
    );
  }
}

class _StudioIdentityCard extends StatelessWidget {
  final TailorProfile profile;
  final VoidCallback onEdit;

  const _StudioIdentityCard({
    required this.profile,
    required this.onEdit,
  });

  @override
  Widget build(BuildContext context) {
    final locationParts = [
      profile.address.city,
      if (profile.address.region != null) profile.address.region!,
      profile.address.countryCode,
    ];
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        profile.businessName,
                        style: AppTextStyles.display(fontSize: 22),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        locationParts.join(', '),
                        style: AppTextStyles.body(
                          color: AppColors.muted,
                          fontSize: 13.5,
                        ),
                      ),
                    ],
                  ),
                ),
                TextButton.icon(
                  key: const Key('edit_business_profile_button'),
                  onPressed: onEdit,
                  icon: const Icon(Icons.edit_outlined, size: 18),
                  label: const Text('Edit'),
                ),
              ],
            ),
            if (profile.bio != null && profile.bio!.isNotEmpty) ...[
              const SizedBox(height: 10),
              Text(
                profile.bio!,
                style: AppTextStyles.body(fontSize: 13.5),
              ),
            ],
            const SizedBox(height: 12),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                Chip(
                  avatar: const Icon(
                    Icons.sell_outlined,
                    size: 16,
                    color: AppColors.oxblood,
                  ),
                  label: Text('${profile.priceBand.displayLabel} band'),
                ),
                Chip(
                  avatar: const Icon(
                    Icons.schedule_outlined,
                    size: 16,
                    color: AppColors.oxblood,
                  ),
                  label: Text('${profile.leadTimeDays} days lead time'),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _StudioActionCard extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final String trailingLabel;
  final VoidCallback onTap;

  const _StudioActionCard({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.trailingLabel,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      child: ListTile(
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        leading: CircleAvatar(
          backgroundColor: AppColors.oxblood.withValues(alpha: 0.1),
          foregroundColor: AppColors.oxblood,
          child: Icon(icon),
        ),
        title: Text(title, style: AppTextStyles.heading(fontSize: 17)),
        subtitle: Text(
          subtitle,
          style: AppTextStyles.body(color: AppColors.muted, fontSize: 13),
        ),
        trailing: TextButton(
          onPressed: onTap,
          child: Text(trailingLabel),
        ),
        onTap: onTap,
      ),
    );
  }
}
