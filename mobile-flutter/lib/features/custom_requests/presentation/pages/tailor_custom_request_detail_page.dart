import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../design_ideas/presentation/widgets/design_spec_widgets.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../state/custom_requests_providers.dart';

/// Tailor view of a matched custom design request with the Send/Update Quote form (`/tailor/custom-requests/:requestId`).
class TailorCustomRequestDetailPage extends ConsumerStatefulWidget {
  final String requestId;

  const TailorCustomRequestDetailPage({super.key, required this.requestId});

  @override
  ConsumerState<TailorCustomRequestDetailPage> createState() =>
      _TailorCustomRequestDetailPageState();
}

class _TailorCustomRequestDetailPageState
    extends ConsumerState<TailorCustomRequestDetailPage> {
  final _priceController = TextEditingController();
  final _daysController = TextEditingController();
  final _descriptionController = TextEditingController();

  bool _prefilled = false;
  bool _isSaving = false;
  bool _isWithdrawing = false;
  String? _errorMessage;

  @override
  void dispose() {
    _priceController.dispose();
    _daysController.dispose();
    _descriptionController.dispose();
    super.dispose();
  }

  void _prefillQuoteIfNeeded(CustomRequestQuote? quote) {
    if (_prefilled || quote == null) return;
    _prefilled = true;
    _priceController.text = (quote.priceMinor ~/ 100).toString();
    _daysController.text = quote.turnaroundDays.toString();
    _descriptionController.text = quote.description;
  }

  Future<void> _submitQuote() async {
    final rawNaira = _priceController.text.replaceAll(',', '').trim();
    final naira = int.tryParse(rawNaira);
    final days = int.tryParse(_daysController.text.trim());
    final description = _descriptionController.text.trim();

    if (naira == null || naira < 100) {
      setState(() => _errorMessage = 'Enter a price of at least ₦100.');
      return;
    }
    if (days == null || days < 1 || days > 365) {
      setState(
        () => _errorMessage = 'Enter a turnaround time between 1 and 365 days.',
      );
      return;
    }
    if (description.length < 5) {
      setState(
        () => _errorMessage =
            'Add a short description for the customer (at least 5 characters).',
      );
      return;
    }

    setState(() {
      _isSaving = true;
      _errorMessage = null;
    });

    try {
      await ref.read(customRequestRepositoryProvider).submitQuote(
            requestId: widget.requestId,
            input: SubmitCustomQuoteInput(
              description: description,
              turnaroundDays: days,
              priceMinor: naira * 100,
            ),
          );
      ref.invalidate(customRequestDetailProvider(widget.requestId));
      ref.read(tailorCustomBoardProvider.notifier).refresh(silent: true);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Your quote has been sent to the customer.')),
      );
    } on AppFailure catch (e) {
      if (mounted) setState(() => _errorMessage = e.message);
    } catch (_) {
      if (mounted) {
        setState(
          () => _errorMessage = 'Could not save your quote. Please try again.',
        );
      }
    } finally {
      if (mounted) setState(() => _isSaving = false);
    }
  }

  Future<void> _withdrawQuote() async {
    setState(() {
      _isWithdrawing = true;
      _errorMessage = null;
    });
    try {
      await ref
          .read(customRequestRepositoryProvider)
          .withdrawQuote(widget.requestId);
      _prefilled = false;
      _priceController.clear();
      _daysController.clear();
      _descriptionController.clear();
      ref.invalidate(customRequestDetailProvider(widget.requestId));
      ref.read(tailorCustomBoardProvider.notifier).refresh(silent: true);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Quote withdrawn.')),
      );
    } on AppFailure catch (e) {
      if (mounted) setState(() => _errorMessage = e.message);
    } finally {
      if (mounted) setState(() => _isWithdrawing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final detailAsync =
        ref.watch(customRequestDetailProvider(widget.requestId));

    return Scaffold(
      appBar: AppBar(title: const Text('Customer design request')),
      body: detailAsync.when(
        loading: () => const RingTLoadingView(message: 'Loading request...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () =>
              ref.invalidate(customRequestDetailProvider(widget.requestId)),
        ),
        data: (detail) {
          final existingQuote =
              detail.quotes.isNotEmpty ? detail.quotes.first : null;
          _prefillQuoteIfNeeded(existingQuote);
          final isOpen = detail.status == CustomRequestStatus.open;
          final parsedNaira =
              int.tryParse(_priceController.text.replaceAll(',', '').trim());

          return SingleChildScrollView(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (detail.designSpec != null) ...[
                  DesignSpecCard(spec: detail.designSpec!),
                  const SizedBox(height: 16),
                ],
                if (detail.photos.isNotEmpty) ...[
                  SizedBox(
                    height: 190,
                    child: ListView.separated(
                      scrollDirection: Axis.horizontal,
                      itemCount: detail.photos.length,
                      separatorBuilder: (_, __) => const SizedBox(width: 10),
                      itemBuilder: (_, i) {
                        final photo = detail.photos[i];
                        return ClipRRect(
                          borderRadius: BorderRadius.circular(14),
                          child: SizedBox(
                            width: 170,
                            height: 190,
                            child: photo.url != null
                                ? LazyNetworkImage(
                                    url: photo.url!,
                                    fit: BoxFit.cover,
                                  )
                                : Container(
                                    color: AppColors.card,
                                    child: const Icon(
                                      Icons.image_outlined,
                                      color: AppColors.muted,
                                    ),
                                  ),
                          ),
                        );
                      },
                    ),
                  ),
                  const SizedBox(height: 14),
                ],
                Card(
                  margin: EdgeInsets.zero,
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          detail.title,
                          style: AppTextStyles.heading(fontSize: 20),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          [
                            detail.city,
                            if (detail.distanceKm != null)
                              '${detail.distanceKm!.toStringAsFixed(1)} km away',
                            if (detail.neededBy != null)
                              'Needed by ${detail.neededBy}',
                          ].join(' • '),
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                        const SizedBox(height: 12),
                        Container(
                          key: const Key('tailor_request_material_banner'),
                          width: double.infinity,
                          padding: const EdgeInsets.all(12),
                          decoration: BoxDecoration(
                            color: AppColors.champagne.withValues(alpha: 0.22),
                            borderRadius: BorderRadius.circular(10),
                            border: Border.all(
                              color: AppColors.gold.withValues(alpha: 0.45),
                            ),
                          ),
                          child: Text(
                            detail.hasMaterial
                                ? 'Customer has their own material — quote tailoring only.'
                                : 'Customer does NOT have material — include fabric cost in your quote.',
                            style: AppTextStyles.label(
                              fontSize: 12.5,
                              color: AppColors.oxblood,
                            ),
                          ),
                        ),
                        const SizedBox(height: 12),
                        Text(
                          detail.description,
                          style: AppTextStyles.body(fontSize: 14),
                        ),
                      ],
                    ),
                  ),
                ),
                const SizedBox(height: 16),
                Card(
                  margin: EdgeInsets.zero,
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          existingQuote != null
                              ? 'Your quote'
                              : 'Send your quote',
                          style: AppTextStyles.heading(fontSize: 18),
                        ),
                        const SizedBox(height: 4),
                        Text(
                          'Give your price, turnaround time, and how you will craft this piece.',
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                        if (_errorMessage != null) ...[
                          const SizedBox(height: 12),
                          ErrorBanner(message: _errorMessage!),
                        ],
                        const SizedBox(height: 14),
                        TextField(
                          key: const Key('tailor_quote_price_field'),
                          controller: _priceController,
                          enabled: isOpen && !_isSaving,
                          keyboardType: TextInputType.number,
                          inputFormatters: [
                            FilteringTextInputFormatter.digitsOnly,
                          ],
                          onChanged: (_) => setState(() {}),
                          decoration: InputDecoration(
                            labelText: detail.hasMaterial
                                ? 'Tailoring price (₦)'
                                : 'Total price including material (₦)',
                            hintText: '45000',
                            helperText: parsedNaira != null && parsedNaira >= 100
                                ? CurrencyFormatter.formatNaira(parsedNaira * 100)
                                : null,
                          ),
                        ),
                        const SizedBox(height: 12),
                        TextField(
                          key: const Key('tailor_quote_days_field'),
                          controller: _daysController,
                          enabled: isOpen && !_isSaving,
                          keyboardType: TextInputType.number,
                          inputFormatters: [
                            FilteringTextInputFormatter.digitsOnly,
                          ],
                          decoration: const InputDecoration(
                            labelText: 'Turnaround time (days)',
                            hintText: '7',
                          ),
                        ),
                        const SizedBox(height: 12),
                        TextField(
                          key: const Key('tailor_quote_description_field'),
                          controller: _descriptionController,
                          enabled: isOpen && !_isSaving,
                          maxLines: 4,
                          maxLength: 1000,
                          decoration: InputDecoration(
                            labelText: 'Description for customer',
                            hintText: detail.hasMaterial
                                ? 'Explain your stitching, finishing, and fitting plan...'
                                : 'Describe the fabric quality you will source, finishing, and fitting plan...',
                          ),
                        ),
                        const SizedBox(height: 14),
                        if (isOpen) ...[
                          TailorFitPrimaryButton(
                            key: const Key('tailor_quote_submit_button'),
                            label: existingQuote != null
                                ? 'Update quote'
                                : 'Send quote',
                            isLoading: _isSaving,
                            onPressed: _isSaving ? null : _submitQuote,
                          ),
                          if (existingQuote != null) ...[
                            const SizedBox(height: 10),
                            TailorFitOutlinedButton(
                              key: const Key('tailor_quote_withdraw_button'),
                              label: _isWithdrawing
                                  ? 'Withdrawing...'
                                  : 'Withdraw quote',
                              onPressed:
                                  _isWithdrawing ? null : _withdrawQuote,
                            ),
                          ],
                        ] else
                          Text(
                            'This request is ${detail.status.label.toLowerCase()} and no longer accepting quotes.',
                            style: AppTextStyles.body(
                              fontSize: 13,
                              color: AppColors.muted,
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
                const SizedBox(height: 24),
              ],
            ),
          );
        },
      ),
    );
  }
}
