import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/support_ticket.dart';
import '../state/support_providers.dart';

/// Shared Help, Support & Disputes center accessible to Customers, Tailors, and Riders (`/support`).
class SupportCenterPage extends ConsumerStatefulWidget {
  const SupportCenterPage({super.key});

  @override
  ConsumerState<SupportCenterPage> createState() => _SupportCenterPageState();
}

class _SupportCenterPageState extends ConsumerState<SupportCenterPage> {
  Future<void> _openContactSupportDialog() async {
    final result = await showDialog<
        ({String? orderId, String subject, String description})>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _CreateTicketDialog(),
    );
    if (result == null || !mounted) return;
    try {
      await ref.read(supportCenterControllerProvider.notifier).submitTicket(
            orderId: result.orderId,
            subject: result.subject,
            description: result.description,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Support request sent. Our team will respond shortly.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _openRaiseDisputeDialog() async {
    final result = await showDialog<({String orderId, String reason})>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _RaiseOrderDisputeDialog(),
    );
    if (result == null || !mounted) return;
    try {
      await ref
          .read(supportCenterControllerProvider.notifier)
          .raiseOrderDispute(
            orderId: result.orderId,
            reason: result.reason,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Order dispute raised. The order is paused while TailorFit reviews it.',
          ),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(supportCenterControllerProvider);
    final controller = ref.read(supportCenterControllerProvider.notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('Help, Support & Disputes')),
      body: LoadingOverlay(
        isLoading: state.isSubmitting,
        message: 'Sending...',
        child: _buildBody(state, controller),
      ),
    );
  }

  Widget _buildBody(
    SupportCenterState state,
    SupportCenterController controller,
  ) {
    if (state.error != null && state.tickets.isEmpty && !state.isLoading) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && state.tickets.isEmpty) {
      return const RingTLoadingView(message: 'Loading your support tickets...');
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          Container(
            padding: const EdgeInsets.all(18),
            decoration: BoxDecoration(
              color: AppColors.oxblood,
              borderRadius: BorderRadius.circular(16),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Need help with an order or account?',
                  style: AppTextStyles.heading(
                    fontSize: 20,
                    color: AppColors.ivory,
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  'Reach TailorFit Support any time or formally pause an active order by raising a dispute.',
                  style: AppTextStyles.body(
                    fontSize: 13.5,
                    color: AppColors.ivory.withValues(alpha: 0.88),
                  ),
                ),
                const SizedBox(height: 16),
                Row(
                  children: [
                    Expanded(
                      child: ElevatedButton.icon(
                        key: const Key('support_contact_button'),
                        style: ElevatedButton.styleFrom(
                          backgroundColor: AppColors.gold,
                          foregroundColor: AppColors.ivory,
                          padding: const EdgeInsets.symmetric(vertical: 12),
                        ),
                        onPressed: _openContactSupportDialog,
                        icon: const Icon(Icons.support_agent_outlined, size: 18),
                        label: const Text('Contact support'),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: OutlinedButton.icon(
                        key: const Key('support_raise_dispute_button'),
                        style: OutlinedButton.styleFrom(
                          foregroundColor: AppColors.champagne,
                          side: const BorderSide(color: AppColors.champagne),
                          padding: const EdgeInsets.symmetric(vertical: 12),
                        ),
                        onPressed: _openRaiseDisputeDialog,
                        icon: const Icon(Icons.gavel_outlined, size: 18),
                        label: const Text('Raise dispute'),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
          const SizedBox(height: 20),
          Text(
            'Your support tickets (${state.tickets.length})',
            style: AppTextStyles.heading(fontSize: 18),
          ),
          const SizedBox(height: 10),
          if (state.tickets.isEmpty)
            const EmptyStateView(
              icon: Icons.mark_chat_read_outlined,
              title: 'No support tickets yet',
              message:
                  'When you contact support, your open and resolved requests appear here.',
            )
          else
            for (final ticket in state.tickets) ...[
              _SupportTicketCard(ticket: ticket),
              const SizedBox(height: 10),
            ],
        ],
      ),
    );
  }
}

class _SupportTicketCard extends StatelessWidget {
  final SupportTicket ticket;

  const _SupportTicketCard({required this.ticket});

  @override
  Widget build(BuildContext context) {
    final badgeColor =
        ticket.isResolved ? AppColors.success : AppColors.gold;
    return Card(
      key: Key('support_ticket_${ticket.id}'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    ticket.subject,
                    style: AppTextStyles.label(fontSize: 15),
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 3,
                  ),
                  decoration: BoxDecoration(
                    color: badgeColor.withValues(alpha: 0.14),
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: Text(
                    ticket.status,
                    style: AppTextStyles.label(
                      fontSize: 11.5,
                      color: badgeColor,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
            if (ticket.orderId != null && ticket.orderId!.trim().isNotEmpty) ...[
              const SizedBox(height: 4),
              Text(
                'Order: ${ticket.orderId}',
                style: AppTextStyles.label(
                  fontSize: 12,
                  color: AppColors.oxblood,
                ),
              ),
            ],
            const SizedBox(height: 6),
            Text(
              ticket.description,
              style: AppTextStyles.body(fontSize: 13.5, color: AppColors.muted),
            ),
            if (ticket.resolutionNote != null &&
                ticket.resolutionNote!.trim().isNotEmpty) ...[
              const SizedBox(height: 10),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(10),
                decoration: BoxDecoration(
                  color: AppColors.ivory,
                  borderRadius: BorderRadius.circular(10),
                  border: Border.all(color: AppColors.border),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Resolution note',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.success,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      ticket.resolutionNote!,
                      style: AppTextStyles.body(fontSize: 13),
                    ),
                  ],
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _CreateTicketDialog extends StatefulWidget {
  const _CreateTicketDialog();

  @override
  State<_CreateTicketDialog> createState() => _CreateTicketDialogState();
}

class _CreateTicketDialogState extends State<_CreateTicketDialog> {
  final _orderIdController = TextEditingController();
  final _subjectController = TextEditingController();
  final _descriptionController = TextEditingController();
  String? _validationError;

  @override
  void dispose() {
    _orderIdController.dispose();
    _subjectController.dispose();
    _descriptionController.dispose();
    super.dispose();
  }

  void _submit() {
    final subject = _subjectController.text.trim();
    final description = _descriptionController.text.trim();
    if (subject.isEmpty) {
      setState(() => _validationError = 'Enter a short subject.');
      return;
    }
    if (description.isEmpty) {
      setState(() => _validationError = 'Describe how we can help.');
      return;
    }
    Navigator.of(context).pop((
      orderId: _orderIdController.text.trim().isEmpty
          ? null
          : _orderIdController.text.trim(),
      subject: subject,
      description: description,
    ));
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Contact TailorFit Support'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextField(
              key: const Key('support_ticket_subject_field'),
              controller: _subjectController,
              maxLength: 120,
              decoration: const InputDecoration(
                labelText: 'Subject',
                hintText: 'e.g. Payment question or delivery issue',
              ),
            ),
            const SizedBox(height: 8),
            TextField(
              key: const Key('support_ticket_order_field'),
              controller: _orderIdController,
              maxLength: 32,
              decoration: const InputDecoration(
                labelText: 'Order ID (optional)',
                hintText: 'e.g. ORD-...',
              ),
            ),
            const SizedBox(height: 8),
            TextField(
              key: const Key('support_ticket_description_field'),
              controller: _descriptionController,
              maxLines: 4,
              maxLength: 1000,
              decoration: const InputDecoration(
                labelText: 'How can we help?',
                hintText: 'Share the details so our team can act quickly.',
              ),
            ),
            if (_validationError != null) ...[
              const SizedBox(height: 6),
              Text(
                _validationError!,
                style: AppTextStyles.body(fontSize: 12.5, color: AppColors.error),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        SizedBox(
          width: 140,
          child: TailorFitPrimaryButton(
            key: const Key('support_ticket_submit_button'),
            label: 'Send ticket',
            onPressed: _submit,
          ),
        ),
      ],
    );
  }
}

class _RaiseOrderDisputeDialog extends StatefulWidget {
  const _RaiseOrderDisputeDialog();

  @override
  State<_RaiseOrderDisputeDialog> createState() =>
      _RaiseOrderDisputeDialogState();
}

class _RaiseOrderDisputeDialogState extends State<_RaiseOrderDisputeDialog> {
  final _orderIdController = TextEditingController();
  final _reasonController = TextEditingController();
  String? _validationError;

  @override
  void dispose() {
    _orderIdController.dispose();
    _reasonController.dispose();
    super.dispose();
  }

  void _submit() {
    final orderId = _orderIdController.text.trim();
    final reason = _reasonController.text.trim();
    if (orderId.isEmpty) {
      setState(() => _validationError = 'Enter the order ID to dispute.');
      return;
    }
    if (reason.isEmpty) {
      setState(() => _validationError = 'Explain why you are raising a dispute.');
      return;
    }
    Navigator.of(context).pop((orderId: orderId, reason: reason));
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Raise an order dispute'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'Raising a dispute pauses the order so TailorFit Support can review it with all parties.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            TextField(
              key: const Key('dispute_order_id_field'),
              controller: _orderIdController,
              maxLength: 32,
              decoration: const InputDecoration(
                labelText: 'Order ID',
                hintText: 'ORD-...',
              ),
            ),
            const SizedBox(height: 8),
            TextField(
              key: const Key('dispute_reason_field'),
              controller: _reasonController,
              maxLines: 3,
              maxLength: 500,
              decoration: const InputDecoration(
                labelText: 'Reason (required)',
                hintText: 'Explain what went wrong.',
              ),
            ),
            if (_validationError != null) ...[
              const SizedBox(height: 6),
              Text(
                _validationError!,
                style: AppTextStyles.body(fontSize: 12.5, color: AppColors.error),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        ElevatedButton(
          key: const Key('dispute_submit_button'),
          style: ElevatedButton.styleFrom(
            backgroundColor: AppColors.error,
            foregroundColor: AppColors.ivory,
          ),
          onPressed: _submit,
          child: const Text('Raise dispute'),
        ),
      ],
    );
  }
}
