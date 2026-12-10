import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/entities/legal_document.dart';
import '../state/legal_provider.dart';
import '../widgets/fabric_liability_checkbox.dart';
import '../widgets/legal_document_sheet.dart';

/// Shown when any API call answers 428 (`terms_acceptance_required`).
/// Loads pending documents via `GET /api/legal/me` and submits via `POST /api/legal/me/accept`.
class TermsReacceptPage extends ConsumerStatefulWidget {
  const TermsReacceptPage({super.key});

  @override
  ConsumerState<TermsReacceptPage> createState() => _TermsReacceptPageState();
}

class _TermsReacceptPageState extends ConsumerState<TermsReacceptPage> {
  bool _checked = false;
  bool _fabricChecked = false;
  bool _submitting = false;
  String? _error;

  Future<void> _accept(List<LegalDocument> pending) async {
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final status = await ref
          .read(legalRepositoryProvider)
          .acceptTerms(pending.map((d) => d.toReference()).toList());
      if (status.allAccepted) {
        ref.read(authControllerProvider.notifier).markTermsAccepted();
      } else {
        ref.invalidate(myTermsStatusProvider);
        setState(() => _error = 'Some documents still need acceptance.');
      }
    } on AppFailure catch (f) {
      setState(() => _error = f.message);
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final statusAsync = ref.watch(myTermsStatusProvider);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Updated Terms'),
        automaticallyImplyLeading: false,
        actions: [
          TextButton(
            onPressed: () => ref.read(authControllerProvider.notifier).logout(),
            child: Text(
              'Sign Out',
              style: AppTextStyles.label(color: AppColors.champagne),
            ),
          ),
        ],
      ),
      body: statusAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading updated legal documents...',
        ),
        error: (err, _) => Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              ErrorBanner(message: err.toString()),
              const SizedBox(height: 16),
              TailorFitPrimaryButton(
                label: 'Retry',
                onPressed: () => ref.invalidate(myTermsStatusProvider),
              ),
            ],
          ),
        ),
        data: (status) {
          final pending = status.pending;
          if (status.allAccepted || pending.isEmpty) {
            WidgetsBinding.instance.addPostFrameCallback((_) {
              if (mounted) {
                ref.read(authControllerProvider.notifier).markTermsAccepted();
              }
            });
            return const RingTLoadingView(message: 'Returning to TailorFit...');
          }

          final fabricAgreement =
              pending.where((d) => d.isFabricLiability).toList();
          final canAccept =
              _checked && (fabricAgreement.isEmpty || _fabricChecked);

          return SafeArea(
            child: ListView(
              padding: const EdgeInsets.all(24),
              children: [
                Text(
                  'Please review our updated terms',
                  style: AppTextStyles.display(fontSize: 26),
                ),
                const SizedBox(height: 8),
                Text(
                  'New versions of the documents below were published. Review and accept them to continue using TailorFit.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 20),
                for (final doc in pending)
                  Card(
                    margin: const EdgeInsets.only(bottom: 12),
                    child: ListTile(
                      title: Text(
                        doc.title,
                        style: AppTextStyles.body(fontWeight: FontWeight.w600),
                      ),
                      subtitle: Text(
                        doc.changeSummary?.isNotEmpty == true
                            ? 'v${doc.version} — ${doc.changeSummary}'
                            : 'Version ${doc.version}',
                        style: AppTextStyles.body(
                          fontSize: 13,
                          color: AppColors.muted,
                        ),
                      ),
                      trailing: const Icon(
                        Icons.chevron_right,
                        color: AppColors.oxblood,
                      ),
                      onTap: () => LegalDocumentSheet.show(context, doc),
                    ),
                  ),
                const SizedBox(height: 8),
                CheckboxListTile(
                  value: _checked,
                  onChanged: (v) => setState(() => _checked = v ?? false),
                  contentPadding: EdgeInsets.zero,
                  activeColor: AppColors.oxblood,
                  controlAffinity: ListTileControlAffinity.leading,
                  title: Text(
                    'I have read and accept the updated documents listed above.',
                    style: AppTextStyles.body(fontSize: 13),
                  ),
                ),
                for (final doc in fabricAgreement)
                  FabricLiabilityCheckbox(
                    document: doc,
                    value: _fabricChecked,
                    onChanged: (v) => setState(() => _fabricChecked = v),
                  ),
                if (_error != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: _error!),
                ],
                const SizedBox(height: 20),
                TailorFitPrimaryButton(
                  label: 'Accept and Continue',
                  isLoading: _submitting,
                  onPressed: canAccept ? () => _accept(pending) : null,
                ),
              ],
            ),
          );
        },
      ),
    );
  }
}
