import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../compliance/domain/entities/due_diligence.dart';
import '../../../compliance/presentation/state/compliance_provider.dart';
import '../../../legal/domain/entities/legal_document.dart';
import '../../../legal/presentation/state/legal_provider.dart';
import '../../../legal/presentation/widgets/legal_document_sheet.dart';
import '../state/rider_profile_provider.dart';
import 'rider_verification_banner.dart';

/// Rider-specific Profile cards shown alongside `ProfileSecuritySection`:
/// - Rider verification banner & Vehicle/KYC onboarding link
/// - Guarantors & Next of Kin status from `/api/compliance/me`
/// - Fabric Care and Liability Agreement acceptance from `/api/legal/me`
class RiderProfileSection extends ConsumerStatefulWidget {
  const RiderProfileSection({super.key});

  @override
  ConsumerState<RiderProfileSection> createState() =>
      _RiderProfileSectionState();
}

class _RiderProfileSectionState extends ConsumerState<RiderProfileSection> {
  bool _loadingLegalDoc = false;

  Future<void> _openFabricLiabilityAgreement() async {
    if (_loadingLegalDoc) return;
    setState(() => _loadingLegalDoc = true);
    try {
      final docs = await ref
          .read(legalRepositoryProvider)
          .getCurrentDocuments(role: 'Rider');
      if (!mounted) return;
      LegalDocument? fabricDoc;
      for (final doc in docs) {
        if (doc.isFabricLiability) {
          fabricDoc = doc;
          break;
        }
      }
      if (fabricDoc == null) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content:
                Text('Fabric Care and Liability Agreement is unavailable.'),
          ),
        );
        return;
      }
      await LegalDocumentSheet.show(context, fabricDoc);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _loadingLegalDoc = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final profileState = ref.watch(riderProfileControllerProvider);
    final complianceAsync = ref.watch(dueDiligenceStatusProvider);
    final termsAsync = ref.watch(myTermsStatusProvider);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        RiderVerificationBanner(
          profile: profileState.profile,
          onOpenOnboarding: () => context.push('/rider/onboarding'),
        ),
        const SizedBox(height: 12),
        Card(
          margin: EdgeInsets.zero,
          child: ListTile(
            key: const Key('rider_profile_onboarding_tile'),
            leading: const Icon(Icons.two_wheeler_outlined,
                color: AppColors.oxblood),
            title: Text(
              'Vehicle, licence & KYC documents',
              style: AppTextStyles.label(fontSize: 15),
            ),
            subtitle: Text(
              profileState.profile == null
                  ? 'Set up your vehicle and upload required photos.'
                  : '${profileState.profile!.vehicleType.label} • ${profileState.profile!.plateNumber}',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            trailing: const Icon(Icons.chevron_right, color: AppColors.muted),
            onTap: () => context.push('/rider/onboarding'),
          ),
        ),
        const SizedBox(height: 12),
        complianceAsync.when(
          loading: () => const SizedBox.shrink(),
          error: (_, __) => const SizedBox.shrink(),
          data: (compliance) {
            final verifiedGuarantors = compliance.guarantors
                .where((g) => g.status == GuarantorStatus.verified)
                .length;
            final totalGuarantors = compliance.guarantors.length;
            final cleared = compliance.canRiderGoOnline;

            return Card(
              key: const Key('rider_guarantors_compliance_card'),
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Icon(
                          cleared
                              ? Icons.verified_user_outlined
                              : Icons.people_outline,
                          color:
                              cleared ? AppColors.success : AppColors.oxblood,
                          size: 20,
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                            'Guarantors & due diligence',
                            style: AppTextStyles.heading(fontSize: 17),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 6),
                    Text(
                      'Riders need 2 guarantors (with at least 1 Verified) before going online. Current: $totalGuarantors added, $verifiedGuarantors verified.',
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.muted,
                      ),
                    ),
                    const SizedBox(height: 10),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        OutlinedButton(
                          key: const Key('rider_open_guarantors_button'),
                          onPressed: () => context.push('/profile/guarantors'),
                          child: const Text('Manage guarantors'),
                        ),
                        OutlinedButton(
                          key: const Key('rider_open_nok_button'),
                          onPressed: () => context.push('/profile/next-of-kin'),
                          child: const Text('Next of kin'),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            );
          },
        ),
        const SizedBox(height: 12),
        termsAsync.when(
          loading: () => const SizedBox.shrink(),
          error: (_, __) => const SizedBox.shrink(),
          data: (terms) {
            AcceptedTerms? acceptedFabric;
            for (final item in terms.accepted) {
              if (item.kind == LegalDocument.fabricLiabilityKind) {
                acceptedFabric = item;
                break;
              }
            }
            if (acceptedFabric == null) return const SizedBox.shrink();
            final acceptedDate = _formatDate(
              acceptedFabric.acceptedAtUtc.toLocal(),
            );
            return Card(
              key: const Key('rider_fabric_liability_card'),
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Fabric Care and Liability Agreement v${acceptedFabric.version}, accepted $acceptedDate',
                      style: AppTextStyles.body(
                        fontSize: 13.5,
                        fontWeight: FontWeight.w600,
                        color: AppColors.ink,
                      ),
                    ),
                    const SizedBox(height: 8),
                    TextButton(
                      key: const Key('rider_read_fabric_liability_button'),
                      style: TextButton.styleFrom(
                        padding: EdgeInsets.zero,
                        minimumSize: const Size(0, 32),
                        tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                      ),
                      onPressed: _loadingLegalDoc
                          ? null
                          : _openFabricLiabilityAgreement,
                      child: Text(
                        _loadingLegalDoc
                            ? 'Loading agreement...'
                            : 'Read agreement',
                      ),
                    ),
                  ],
                ),
              ),
            );
          },
        ),
      ],
    );
  }
}

String _formatDate(DateTime date) {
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
  return '${date.day} ${months[date.month - 1]} ${date.year}';
}
