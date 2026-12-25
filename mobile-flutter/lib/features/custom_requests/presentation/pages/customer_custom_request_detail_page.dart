import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../design_ideas/presentation/widgets/design_spec_widgets.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../state/custom_requests_providers.dart';

/// Customer view of a single custom design request and all tailor quotes (`/customer/custom-requests/:requestId`).
class CustomerCustomRequestDetailPage extends ConsumerStatefulWidget {
  final String requestId;

  const CustomerCustomRequestDetailPage({super.key, required this.requestId});

  @override
  ConsumerState<CustomerCustomRequestDetailPage> createState() =>
      _CustomerCustomRequestDetailPageState();
}

class _CustomerCustomRequestDetailPageState
    extends ConsumerState<CustomerCustomRequestDetailPage> {
  bool _isClosing = false;
  bool _isSending = false;

  Future<void> _sendToTailors() async {
    setState(() => _isSending = true);
    try {
      await ref
          .read(customRequestRepositoryProvider)
          .publishRequest(widget.requestId);
      ref.invalidate(customRequestDetailProvider(widget.requestId));
      ref.read(customerCustomRequestsProvider.notifier).refresh(silent: true);
    } on AppFailure catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(e.message)));
      }
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  Future<void> _closeRequest() async {
    final confirm = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Close this request?'),
        content: const Text(
          'Tailors will no longer be able to send quotes on this design.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Keep open'),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(
              'Close request',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          ),
        ],
      ),
    );
    if (confirm != true || !mounted) return;

    setState(() => _isClosing = true);
    try {
      await ref
          .read(customRequestRepositoryProvider)
          .closeRequest(widget.requestId);
      ref.invalidate(customRequestDetailProvider(widget.requestId));
      ref.read(customerCustomRequestsProvider.notifier).refresh(silent: true);
    } on AppFailure catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(e.message)));
      }
    } finally {
      if (mounted) setState(() => _isClosing = false);
    }
  }

  void _pickTailorQuote(CustomRequestDetail detail, CustomRequestQuote quote) {
    context.push(
      '/customer/orders/new',
      extra: CustomQuoteCheckoutArgs(
        customQuoteId: quote.quoteId,
        title: detail.title,
        tailorId: quote.tailorId,
        tailorBusinessName: quote.tailorBusinessName,
        priceMinor: quote.priceMinor,
        turnaroundDays: quote.turnaroundDays,
        hasMaterial: detail.hasMaterial,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final detailAsync =
        ref.watch(customRequestDetailProvider(widget.requestId));

    return Scaffold(
      appBar: AppBar(title: const Text('Design quotes')),
      body: detailAsync.when(
        loading: () => const RingTLoadingView(message: 'Loading quotes...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () =>
              ref.invalidate(customRequestDetailProvider(widget.requestId)),
        ),
        data: (detail) => RefreshIndicator(
          color: AppColors.oxblood,
          onRefresh: () async {
            ref.invalidate(customRequestDetailProvider(widget.requestId));
            await ref
                .read(customRequestDetailProvider(widget.requestId).future);
          },
          child: SingleChildScrollView(
            physics: const AlwaysScrollableScrollPhysics(),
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
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                detail.title,
                                style: AppTextStyles.heading(fontSize: 20),
                              ),
                            ),
                            const SizedBox(width: 8),
                            Container(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 10,
                                vertical: 4,
                              ),
                              decoration: BoxDecoration(
                                color: AppColors.oxblood.withValues(alpha: 0.1),
                                borderRadius: BorderRadius.circular(20),
                              ),
                              child: Text(
                                detail.status.label,
                                style: AppTextStyles.label(
                                  fontSize: 11.5,
                                  color: AppColors.oxblood,
                                ),
                              ),
                            ),
                          ],
                        ),
                        const SizedBox(height: 10),
                        Wrap(
                          spacing: 8,
                          runSpacing: 6,
                          children: [
                            _InfoChip(
                              icon: detail.hasMaterial
                                  ? Icons.check_circle_outline
                                  : Icons.shopping_bag_outlined,
                              label: detail.hasMaterial
                                  ? 'I have material'
                                  : 'Tailor supplies material',
                            ),
                            _InfoChip(
                              icon: Icons.location_on_outlined,
                              label: detail.city,
                            ),
                            if (detail.category != null)
                              _InfoChip(
                                icon: Icons.style_outlined,
                                label: detail.category!,
                              ),
                            if (detail.neededBy != null)
                              _InfoChip(
                                icon: Icons.event_outlined,
                                label: 'By ${detail.neededBy}',
                              ),
                          ],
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
                if (detail.status == CustomRequestStatus.awarded &&
                    detail.orderId != null) ...[
                  const SizedBox(height: 14),
                  Card(
                    color: AppColors.oxblood,
                    margin: EdgeInsets.zero,
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Row(
                        children: [
                          const Icon(
                            Icons.check_circle,
                            color: AppColors.champagne,
                          ),
                          const SizedBox(width: 12),
                          Expanded(
                            child: Text(
                              'Tailor chosen! Your order is ready.',
                              style: AppTextStyles.label(
                                color: AppColors.ivory,
                                fontSize: 14,
                              ),
                            ),
                          ),
                          ElevatedButton(
                            key: const Key('custom_request_view_order_button'),
                            style: ElevatedButton.styleFrom(
                              backgroundColor: AppColors.gold,
                              foregroundColor: AppColors.ivory,
                            ),
                            onPressed: () => context
                                .push('/customer/orders/${detail.orderId}'),
                            child: const Text('View order'),
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 18),
                Text(
                  'Tailor quotes (${detail.quotes.length})',
                  style: AppTextStyles.heading(fontSize: 19),
                ),
                const SizedBox(height: 10),
                if (detail.quotes.isEmpty)
                  Card(
                    margin: EdgeInsets.zero,
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Column(
                        children: [
                          const Icon(
                            Icons.hourglass_bottom_rounded,
                            size: 32,
                            color: AppColors.gold,
                          ),
                          const SizedBox(height: 10),
                          Text(
                            detail.matchedTailorCount > 0
                                ? 'Sent to ${detail.matchedTailorCount} verified tailors'
                                : 'Not sent to any tailor yet',
                            style: AppTextStyles.heading(fontSize: 16),
                            textAlign: TextAlign.center,
                          ),
                          const SizedBox(height: 6),
                          Text(
                            detail.matchedTailorCount > 0
                                ? 'Quotes with price, turnaround time, and tailor notes will appear here as soon as tailors respond.'
                                : 'New tailors join often. Send it again later, or pick a ready-made design.',
                            style: AppTextStyles.body(
                              fontSize: 13,
                              color: AppColors.muted,
                            ),
                            textAlign: TextAlign.center,
                          ),
                        ],
                      ),
                    ),
                  )
                else
                  for (final quote in detail.quotes) ...[
                    _TailorQuoteCard(
                      quote: quote,
                      canPick: detail.status == CustomRequestStatus.open &&
                          quote.status == CustomQuoteStatus.submitted,
                      onPick: () => _pickTailorQuote(detail, quote),
                      onViewTailor: () =>
                          context.push('/customer/tailors/${quote.tailorId}'),
                    ),
                    const SizedBox(height: 12),
                  ],
                if (detail.status == CustomRequestStatus.draft) ...[
                  const SizedBox(height: 8),
                  TailorFitPrimaryButton(
                    key: const Key('custom_request_send_button'),
                    label: _isSending ? 'Sending...' : 'Send to tailors',
                    onPressed: _isSending ? null : _sendToTailors,
                  ),
                ],
                if (detail.status == CustomRequestStatus.open ||
                    detail.status == CustomRequestStatus.draft) ...[
                  const SizedBox(height: 8),
                  TailorFitOutlinedButton(
                    key: const Key('custom_request_close_button'),
                    label: _isClosing ? 'Closing...' : 'Close request',
                    onPressed: _isClosing ? null : _closeRequest,
                  ),
                ],
                const SizedBox(height: 24),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _TailorQuoteCard extends StatelessWidget {
  final CustomRequestQuote quote;
  final bool canPick;
  final VoidCallback onPick;
  final VoidCallback onViewTailor;

  const _TailorQuoteCard({
    required this.quote,
    required this.canPick,
    required this.onPick,
    required this.onViewTailor,
  });

  @override
  Widget build(BuildContext context) {
    final isSelected = quote.status == CustomQuoteStatus.selected;

    return Card(
      key: Key('quote_card_${quote.quoteId}'),
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(
          color: isSelected ? AppColors.success : AppColors.border,
          width: isSelected ? 1.5 : 1,
        ),
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: InkWell(
                    onTap: onViewTailor,
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          quote.tailorBusinessName,
                          style: AppTextStyles.heading(fontSize: 17),
                        ),
                        const SizedBox(height: 3),
                        Text(
                          [
                            quote.tailorCity,
                            if (quote.distanceKm != null)
                              '${quote.distanceKm!.toStringAsFixed(1)} km away',
                            if (quote.tailorAverageRating != null)
                              '★ ${quote.tailorAverageRating!.toStringAsFixed(1)} (${quote.tailorRatingCount})',
                          ].join(' • '),
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
                Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Text(
                      CurrencyFormatter.formatNaira(quote.priceMinor),
                      style: AppTextStyles.heading(
                        fontSize: 18,
                        color: AppColors.oxblood,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      'Ready in ${quote.turnaroundDays} ${quote.turnaroundDays == 1 ? 'day' : 'days'}',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.gold,
                      ),
                    ),
                  ],
                ),
              ],
            ),
            const SizedBox(height: 10),
            Text(
              quote.description,
              style: AppTextStyles.body(fontSize: 13.5),
            ),
            if (isSelected) ...[
              const SizedBox(height: 10),
              Text(
                'Chosen tailor',
                style: AppTextStyles.label(
                  fontSize: 12.5,
                  color: AppColors.success,
                ),
              ),
            ] else if (canPick) ...[
              const SizedBox(height: 14),
              SizedBox(
                width: double.infinity,
                child: ElevatedButton(
                  key: Key('pick_quote_button_${quote.quoteId}'),
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppColors.gold,
                    foregroundColor: AppColors.ivory,
                  ),
                  onPressed: onPick,
                  child: Text('Choose ${quote.tailorBusinessName}'),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _InfoChip extends StatelessWidget {
  final IconData icon;
  final String label;

  const _InfoChip({required this.icon, required this.label});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: AppColors.border),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 14, color: AppColors.oxblood),
          const SizedBox(width: 5),
          Text(label, style: AppTextStyles.label(fontSize: 12)),
        ],
      ),
    );
  }
}
