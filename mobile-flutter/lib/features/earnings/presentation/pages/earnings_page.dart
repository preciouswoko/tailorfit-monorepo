import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/earnings_entities.dart';
import '../state/earnings_providers.dart';

/// Shared Earnings tab used by Tailor Studio (T18) and Rider (T22).
class EarningsPage extends ConsumerStatefulWidget {
  final ValueChanged<String> onOpenOrder;
  final ValueChanged<PayoutItem>? onOpenPayout;
  final bool showTotalsSummary;
  final bool showTailorDebt;

  const EarningsPage({
    super.key,
    required this.onOpenOrder,
    this.onOpenPayout,
    this.showTotalsSummary = false,
    this.showTailorDebt = false,
  });

  @override
  ConsumerState<EarningsPage> createState() => _EarningsPageState();
}

class _EarningsPageState extends ConsumerState<EarningsPage> {
  final ScrollController _scrollController = ScrollController();

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final pos = _scrollController.position;
    if (pos.pixels >= pos.maxScrollExtent - 240) {
      ref.read(earningsFeedControllerProvider.notifier).loadMorePayouts();
    }
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  Future<void> _refresh() async {
    ref.invalidate(payoutAccountProvider);
    if (widget.showTailorDebt) {
      ref.invalidate(tailorDebtProvider);
    }
    await ref
        .read(earningsFeedControllerProvider.notifier)
        .refreshAll(silent: true);
  }

  Future<void> _openPayoutAccountForm() async {
    final changed = await context.push<bool>('/profile/payout-account');
    if (changed == true && mounted) {
      ref.invalidate(payoutAccountProvider);
    }
  }

  Future<void> _openInvoiceSupportDialog(FabricInvoice invoice) async {
    final sent = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (_) => _InvoiceSupportDialog(invoice: invoice),
    );
    if (sent == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Support ticket sent. Our team will respond shortly.'),
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final accountAsync = ref.watch(payoutAccountProvider);
    final debtAsync =
        widget.showTailorDebt ? ref.watch(tailorDebtProvider) : null;
    final feed = ref.watch(earningsFeedControllerProvider);
    final controller = ref.read(earningsFeedControllerProvider.notifier);

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: _refresh,
      child: ListView(
        controller: _scrollController,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          if (widget.showTotalsSummary) ...[
            _EarningsTotalsSummaryCard(
              payouts: feed.payouts,
              hasMorePayouts: feed.hasMorePayouts,
            ),
            const SizedBox(height: 20),
          ],
          if (debtAsync != null)
            debtAsync.when(
              loading: () => const SizedBox.shrink(),
              error: (_, __) => const SizedBox.shrink(),
              data: (debt) => debt.owedMinor > 0
                  ? Padding(
                      padding: const EdgeInsets.only(bottom: 20),
                      child: _TailorDebtCard(
                        debt: debt,
                        onOpenOrder: widget.onOpenOrder,
                      ),
                    )
                  : const SizedBox.shrink(),
            ),
          Text('Payout account', style: AppTextStyles.heading(fontSize: 20)),
          const SizedBox(height: 10),
          accountAsync.when(
            loading: () => const SizedBox(
              height: 110,
              child: RingTLoadingView(message: 'Loading payout account...'),
            ),
            error: (error, _) => ErrorStateView(
              error: error,
              onRetry: () => ref.invalidate(payoutAccountProvider),
            ),
            data: (account) => _PayoutAccountCard(
              account: account,
              onSetOrChange: _openPayoutAccountForm,
            ),
          ),
          const SizedBox(height: 24),
          Text('Payouts', style: AppTextStyles.heading(fontSize: 20)),
          const SizedBox(height: 10),
          _buildPayoutsSection(feed, controller),
          const SizedBox(height: 24),
          Text(
            'Fabric damage invoices',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          const SizedBox(height: 10),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                _InvoiceFilterChip(
                  label: 'All',
                  selected: feed.invoiceFilter == null,
                  onTap: () => controller.setInvoiceFilter(null),
                ),
                const SizedBox(width: 8),
                for (final status in FabricInvoiceStatus.values) ...[
                  _InvoiceFilterChip(
                    label: status.label,
                    selected: feed.invoiceFilter == status,
                    onTap: () => controller.setInvoiceFilter(status),
                  ),
                  const SizedBox(width: 8),
                ],
              ],
            ),
          ),
          const SizedBox(height: 10),
          _buildInvoicesSection(feed, controller),
        ],
      ),
    );
  }

  Widget _buildPayoutsSection(
    EarningsFeedState feed,
    EarningsFeedController controller,
  ) {
    if (feed.payoutsError != null && feed.payouts.isEmpty) {
      return ErrorStateView(
        error: feed.payoutsError!,
        onRetry: () => controller.loadPayouts(),
      );
    }
    if (feed.payoutsLoading && feed.payouts.isEmpty) {
      return const SizedBox(
        height: 120,
        child: RingTLoadingView(message: 'Loading payouts...'),
      );
    }
    if (feed.payouts.isEmpty) {
      return const EmptyStateView(
        icon: Icons.account_balance_wallet_outlined,
        title: 'No payouts yet',
        message: 'Your order advances and balances will appear here.',
      );
    }

    return Column(
      children: [
        for (final payout in feed.payouts) ...[
          _PayoutRowCard(
            payout: payout,
            onTap: () {
              if (widget.onOpenPayout != null) {
                widget.onOpenPayout!(payout);
              } else {
                widget.onOpenOrder(payout.orderId);
              }
            },
          ),
          const SizedBox(height: 10),
        ],
        if (feed.payoutsLoadingMore)
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 12),
            child: SizedBox(
              width: 36,
              height: 36,
              child: RingTLoadingView(),
            ),
          ),
      ],
    );
  }

  Widget _buildInvoicesSection(
    EarningsFeedState feed,
    EarningsFeedController controller,
  ) {
    if (feed.invoicesError != null && feed.invoices.isEmpty) {
      return ErrorStateView(
        error: feed.invoicesError!,
        onRetry: () => controller.loadInvoices(),
      );
    }
    if (feed.invoicesLoading && feed.invoices.isEmpty) {
      return const SizedBox(
        height: 120,
        child: RingTLoadingView(message: 'Loading fabric invoices...'),
      );
    }
    if (feed.invoices.isEmpty) {
      return const EmptyStateView(
        icon: Icons.description_outlined,
        title: 'No fabric damage invoices',
        message: 'Any fabric liability invoices will appear here.',
      );
    }

    return Column(
      children: [
        for (final invoice in feed.invoices) ...[
          _FabricInvoiceCard(
            invoice: invoice,
            onContactSupport: () => _openInvoiceSupportDialog(invoice),
          ),
          const SizedBox(height: 10),
        ],
      ],
    );
  }
}

class _TailorDebtCard extends StatelessWidget {
  final TailorDebt debt;
  final ValueChanged<String> onOpenOrder;

  const _TailorDebtCard({
    required this.debt,
    required this.onOpenOrder,
  });

  @override
  Widget build(BuildContext context) {
    final owedText = CurrencyFormatter.formatNaira(debt.owedMinor);

    return Card(
      key: const Key('tailor_debt_card'),
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(color: AppColors.error.withValues(alpha: 0.45)),
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.account_balance_outlined,
                  size: 20,
                  color: AppColors.error,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    'What you owe',
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 8),
            Container(
              width: double.infinity,
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppColors.errorSurface,
                borderRadius: BorderRadius.circular(12),
              ),
              child: Text(
                'You owe TailorFit $owedText. It is taken from your next payouts.',
                key: const Key('tailor_debt_summary_text'),
                style: AppTextStyles.body(
                  fontSize: 13.5,
                  color: AppColors.ink,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
            if (debt.entries.isNotEmpty) ...[
              const SizedBox(height: 12),
              for (var i = 0; i < debt.entries.length; i++) ...[
                if (i > 0)
                  const Divider(height: 16, color: AppColors.border),
                _TailorDebtEntryRow(
                  entry: debt.entries[i],
                  onOpenOrder: onOpenOrder,
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }
}

class _TailorDebtEntryRow extends StatelessWidget {
  final TailorDebtEntry entry;
  final ValueChanged<String> onOpenOrder;

  const _TailorDebtEntryRow({
    required this.entry,
    required this.onOpenOrder,
  });

  @override
  Widget build(BuildContext context) {
    final isCharge = entry.amountMinor > 0;
    final absFormatted = CurrencyFormatter.formatNaira(entry.amountMinor.abs());
    final signedAmount = isCharge ? '+$absFormatted' : '-$absFormatted';
    final hasOrder = entry.orderId != null && entry.orderId!.trim().isNotEmpty;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Flexible(
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                decoration: BoxDecoration(
                  color: isCharge
                      ? AppColors.errorSurface
                      : AppColors.champagne.withValues(alpha: 0.3),
                  borderRadius: BorderRadius.circular(14),
                ),
                child: Text(
                  entry.kind.label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: AppTextStyles.label(
                    fontSize: 11.5,
                    color: isCharge ? AppColors.error : AppColors.oxblood,
                  ),
                ),
              ),
            ),
            const SizedBox(width: 8),
            Text(
              signedAmount,
              style: AppTextStyles.label(
                fontSize: 14,
                color: isCharge ? AppColors.error : AppColors.success,
              ),
            ),
          ],
        ),
        if (entry.description.trim().isNotEmpty) ...[
          const SizedBox(height: 4),
          Text(
            entry.description.trim(),
            style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
          ),
        ],
        const SizedBox(height: 4),
        Wrap(
          spacing: 6,
          runSpacing: 2,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            Text(
              _formatDayMonthYear(entry.atUtc.toLocal()),
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
            if (hasOrder) ...[
              Text(
                '·',
                style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
              ),
              InkWell(
                onTap: () => onOpenOrder(entry.orderId!.trim()),
                child: Text(
                  'Order ${entry.orderId!.trim()}',
                  style: AppTextStyles.label(
                    fontSize: 12,
                    color: AppColors.oxblood,
                  ),
                ),
              ),
            ],
          ],
        ),
      ],
    );
  }
}

class _EarningsTotalsSummaryCard extends StatelessWidget {
  final List<PayoutItem> payouts;
  final bool hasMorePayouts;

  const _EarningsTotalsSummaryCard({
    required this.payouts,
    required this.hasMorePayouts,
  });

  static bool _countsTowardTotal(PayoutStatus status) => switch (status) {
        PayoutStatus.paid ||
        PayoutStatus.queued ||
        PayoutStatus.held ||
        PayoutStatus.sending ||
        PayoutStatus.sent =>
          true,
        PayoutStatus.failed => false,
      };

  @override
  Widget build(BuildContext context) {
    final nowLocal = DateTime.now();
    final startOfWeek = DateTime(
      nowLocal.year,
      nowLocal.month,
      nowLocal.day,
    ).subtract(Duration(days: nowLocal.weekday - 1));

    var thisWeekMinor = 0;
    var allTimeMinor = 0;
    for (final p in payouts) {
      if (!_countsTowardTotal(p.status)) continue;
      allTimeMinor += p.amountMinor;
      final createdLocal = p.createdAtUtc.toLocal();
      if (!createdLocal.isBefore(startOfWeek)) {
        thisWeekMinor += p.amountMinor;
      }
    }

    return Container(
      key: const Key('rider_earnings_totals_card'),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(16),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'This week',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.champagne,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      CurrencyFormatter.formatNaira(thisWeekMinor),
                      key: const Key('rider_earnings_week_total'),
                      style: AppTextStyles.heading(
                        fontSize: 22,
                        color: AppColors.ivory,
                      ),
                    ),
                  ],
                ),
              ),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      hasMorePayouts ? 'Loaded total' : 'All time',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.champagne,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      CurrencyFormatter.formatNaira(allTimeMinor),
                      key: const Key('rider_earnings_all_time_total'),
                      style: AppTextStyles.heading(
                        fontSize: 22,
                        color: AppColors.ivory,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 10),
          Text(
            hasMorePayouts
                ? 'Totals are from the ${payouts.length} loaded paid and pending payouts (scroll to load more).'
                : 'Totals are from loaded paid and pending payouts.',
            style: AppTextStyles.body(
              fontSize: 12,
              color: AppColors.champagne,
            ),
          ),
        ],
      ),
    );
  }
}

class _PayoutAccountCard extends StatelessWidget {
  final PayoutAccount? account;
  final VoidCallback onSetOrChange;

  const _PayoutAccountCard({
    required this.account,
    required this.onSetOrChange,
  });

  @override
  Widget build(BuildContext context) {
    if (account == null) {
      return Card(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'No payout account set yet',
                style: AppTextStyles.label(fontSize: 15),
              ),
              const SizedBox(height: 6),
              Text(
                'Add your Nigerian bank account so TailorFit can send your advances and balances.',
                style: AppTextStyles.body(
                  color: AppColors.muted,
                  fontSize: 13,
                ),
              ),
              const SizedBox(height: 14),
              FilledButton(
                key: const Key('set_payout_account_button'),
                style: FilledButton.styleFrom(
                  backgroundColor: AppColors.oxblood,
                  foregroundColor: AppColors.ivory,
                ),
                onPressed: onSetOrChange,
                child: const Text('Set payout account'),
              ),
            ],
          ),
        ),
      );
    }

    final acc = account!;
    return Card(
      key: const Key('payout_account_card'),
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
                    acc.bankName,
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
                TextButton(
                  key: const Key('change_payout_account_button'),
                  onPressed: onSetOrChange,
                  child: const Text('Change'),
                ),
              ],
            ),
            Text(
              '${acc.accountNumberMasked} • ${acc.accountName}',
              style: AppTextStyles.body(
                fontSize: 14,
                fontWeight: FontWeight.w600,
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'Payouts go here from ${_formatDayMonthTime(acc.payableFromUtc.toLocal())}',
              style: AppTextStyles.body(
                color: AppColors.muted,
                fontSize: 13,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _PayoutRowCard extends StatelessWidget {
  final PayoutItem payout;
  final VoidCallback onTap;

  const _PayoutRowCard({
    required this.payout,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final note =
        payout.blockedReason ?? payout.holdReason ?? payout.failureReason;

    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('payout_row_${payout.payoutId}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      payout.purpose.plainLabel,
                      style: AppTextStyles.label(fontSize: 14.5),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Text(
                    CurrencyFormatter.formatNaira(payout.amountMinor),
                    style: AppTextStyles.label(
                      color: AppColors.oxblood,
                      fontSize: 15,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              Row(
                children: [
                  Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 9,
                      vertical: 3,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.28),
                      borderRadius: BorderRadius.circular(16),
                    ),
                    child: Text(
                      payout.status.label,
                      style: AppTextStyles.label(
                        color: AppColors.oxblood,
                        fontSize: 11.5,
                      ),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      'Order ${payout.orderId}',
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.muted,
                      ),
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                ],
              ),
              if (note != null && note.trim().isNotEmpty) ...[
                const SizedBox(height: 8),
                Text(
                  note.trim(),
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.error,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _FabricInvoiceCard extends StatelessWidget {
  final FabricInvoice invoice;
  final VoidCallback onContactSupport;

  const _FabricInvoiceCard({
    required this.invoice,
    required this.onContactSupport,
  });

  @override
  Widget build(BuildContext context) {
    final acceptedDate =
        _formatDayMonthYear(invoice.agreementAcceptedAtUtc.toLocal());
    final dueDate = _formatDayMonthYear(invoice.dueAtUtc.toLocal());

    return Card(
      key: Key('fabric_invoice_card_${invoice.invoiceId}'),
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
                    invoice.invoiceId,
                    style: AppTextStyles.heading(fontSize: 17),
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 9,
                    vertical: 3,
                  ),
                  decoration: BoxDecoration(
                    color: invoice.status == FabricInvoiceStatus.unpaid
                        ? AppColors.error.withValues(alpha: 0.12)
                        : AppColors.champagne.withValues(alpha: 0.28),
                    borderRadius: BorderRadius.circular(16),
                  ),
                  child: Text(
                    invoice.status.label,
                    style: AppTextStyles.label(
                      color: invoice.status == FabricInvoiceStatus.unpaid
                          ? AppColors.error
                          : AppColors.oxblood,
                      fontSize: 11.5,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              'Order ${invoice.orderId} • Due $dueDate',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            const SizedBox(height: 8),
            Text(
              'Amount: ${CurrencyFormatter.formatNaira(invoice.amountMinor)} • Outstanding: ${CurrencyFormatter.formatNaira(invoice.outstandingMinor)}',
              style: AppTextStyles.label(fontSize: 13.5),
            ),
            const SizedBox(height: 8),
            Text(invoice.reason, style: AppTextStyles.body(fontSize: 13.5)),
            const SizedBox(height: 8),
            Text(
              'Under the Fabric Care and Liability Agreement v${invoice.agreementVersion} you accepted on $acceptedDate',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            const SizedBox(height: 10),
            Text(
              'Quote ${invoice.invoiceId} when you pay. Contact support if this is wrong.',
              style: AppTextStyles.body(fontSize: 13),
            ),
            const SizedBox(height: 10),
            OutlinedButton.icon(
              key: Key('invoice_support_button_${invoice.invoiceId}'),
              onPressed: onContactSupport,
              icon: const Icon(Icons.support_agent_outlined, size: 18),
              label: const Text('Contact support'),
            ),
          ],
        ),
      ),
    );
  }
}

class _InvoiceFilterChip extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _InvoiceFilterChip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return ChoiceChip(
      selected: selected,
      onSelected: (_) => onTap(),
      selectedColor: AppColors.oxblood,
      backgroundColor: AppColors.card,
      label: Text(
        label,
        style: AppTextStyles.label(
          color: selected ? AppColors.ivory : AppColors.ink,
          fontSize: 12.5,
        ),
      ),
    );
  }
}

const _months = [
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

String _formatDayMonthTime(DateTime date) {
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${date.day} ${_months[date.month - 1]}, $hh:$mm';
}

String _formatDayMonthYear(DateTime date) {
  return '${date.day} ${_months[date.month - 1]} ${date.year}';
}

class _InvoiceSupportDialog extends ConsumerStatefulWidget {
  final FabricInvoice invoice;

  const _InvoiceSupportDialog({required this.invoice});

  @override
  ConsumerState<_InvoiceSupportDialog> createState() =>
      _InvoiceSupportDialogState();
}

class _InvoiceSupportDialogState extends ConsumerState<_InvoiceSupportDialog> {
  final _descCtrl = TextEditingController();
  String? _errorText;
  bool _submitting = false;

  @override
  void dispose() {
    _descCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final desc = _descCtrl.text.trim();
    if (desc.isEmpty) {
      setState(() => _errorText = 'Please enter a message.');
      return;
    }
    setState(() {
      _submitting = true;
      _errorText = null;
    });
    try {
      await ref.read(earningsRepositoryProvider).createSupportTicket(
            orderId: widget.invoice.orderId,
            subject: 'Fabric damage invoice ${widget.invoice.invoiceId}',
            description: desc,
          );
      if (!mounted) return;
      Navigator.of(context).pop(true);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _errorText = failure.message;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _errorText = 'Could not send your message. Please try again.';
      });
    } finally {
      if (mounted) {
        setState(() => _submitting = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: Text('Contact support (${widget.invoice.invoiceId})'),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'Tell our team what happened with order ${widget.invoice.orderId}.',
            style: AppTextStyles.body(fontSize: 13),
          ),
          const SizedBox(height: 12),
          TextField(
            key: const Key('invoice_support_description_field'),
            controller: _descCtrl,
            maxLines: 4,
            enabled: !_submitting,
            decoration: InputDecoration(
              labelText: 'Message',
              hintText: 'Explain why this invoice is wrong or add details',
              errorText: _errorText,
            ),
            onChanged: (_) {
              if (_errorText != null) {
                setState(() => _errorText = null);
              }
            },
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('submit_invoice_support_button'),
          onPressed: _submitting ? null : _submit,
          child: const Text('Send ticket'),
        ),
      ],
    );
  }
}
