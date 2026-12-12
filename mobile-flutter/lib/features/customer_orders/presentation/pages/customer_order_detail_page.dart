import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../auth/domain/entities/user_role.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../checkout/presentation/widgets/order_charges_summary_card.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../state/customer_order_providers.dart';

/// Decides whether an incoming notification should trigger a reload of
/// [CustomerOrderDetailPage] for [currentOrderId].
///
/// Only applies to [UserRole.customer]. When [notificationOrderId] is present
/// (T22a+), refreshes only for that exact order; otherwise falls back to
/// customer order title matching.
bool shouldRefreshCustomerOrderForNotification({
  required String currentOrderId,
  required UserRole? role,
  required String? title,
  required String? notificationOrderId,
}) {
  if (role != UserRole.customer) return false;
  final trimmedOrderId = notificationOrderId?.trim();
  if (trimmedOrderId != null && trimmedOrderId.isNotEmpty) {
    return trimmedOrderId == currentOrderId;
  }
  return NotificationRouteResolver.isCustomerOrderRefreshTitle(title, role);
}

/// Minimal customer order detail page (`/customer/orders/:orderId`).
/// Task T23 extends this page with live delivery tracking.
class CustomerOrderDetailPage extends ConsumerStatefulWidget {
  final String orderId;

  const CustomerOrderDetailPage({
    super.key,
    required this.orderId,
  });

  @override
  ConsumerState<CustomerOrderDetailPage> createState() =>
      _CustomerOrderDetailPageState();
}

class _CustomerOrderDetailPageState
    extends ConsumerState<CustomerOrderDetailPage> {
  StreamSubscription<RemoteMessage>? _fcmSub;
  final Set<String> _seenNotificationIds = <String>{};

  @override
  void initState() {
    super.initState();
    final existing = ref.read(notificationsControllerProvider).items;
    for (final item in existing) {
      _seenNotificationIds.add(item.id);
    }
    _attachPushListener();
  }

  void _attachPushListener() {
    try {
      _fcmSub = FirebaseMessaging.onMessage.listen((message) {
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        final notificationOrderId =
            (message.data['orderId'] ?? message.data['OrderId'])?.toString();
        final role = ref.read(authControllerProvider).session?.role;
        if (shouldRefreshCustomerOrderForNotification(
              currentOrderId: widget.orderId,
              role: role,
              title: title,
              notificationOrderId: notificationOrderId,
            ) &&
            mounted) {
          ref
              .read(
                customerOrderDetailControllerProvider(widget.orderId).notifier,
              )
              .load(silent: true);
        }
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  @override
  void dispose() {
    _fcmSub?.cancel();
    super.dispose();
  }

  Future<void> _pay(CustomerOrderDetailController controller) async {
    final checkout = await controller.startPayment();
    if (!mounted || checkout == null) return;

    final launcher = ref.read(paystackCheckoutLauncherProvider);
    await launcher(
      context,
      authorizationUrl: checkout.authorizationUrl,
      callbackUrl: controller.paymentCallbackUrl,
    );
    if (!mounted) return;

    // Never trust the web view redirect; always confirm via GET /api/payments/{ref}.
    await controller.confirmPayment(checkout.reference);
  }

  Future<void> _cancelOrder(CustomerOrderDetailController controller) async {
    final reasonController = TextEditingController();
    String? errorText;

    final reason = await showDialog<String>(
      context: context,
      barrierDismissible: false,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDialogState) => AlertDialog(
          title: const Text('Cancel order'),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Text('Tell us why you want to cancel this order.'),
              const SizedBox(height: 12),
              TextField(
                key: const Key('cancel_order_reason_field'),
                controller: reasonController,
                maxLines: 3,
                maxLength: 500,
                decoration: InputDecoration(
                  labelText: 'Reason',
                  errorText: errorText,
                ),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(),
              child: const Text('Keep order'),
            ),
            FilledButton(
              key: const Key('confirm_cancel_order_button'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.error,
                foregroundColor: AppColors.ivory,
              ),
              onPressed: () {
                final trimmed = reasonController.text.trim();
                if (trimmed.isEmpty) {
                  setDialogState(() => errorText = 'Please provide a reason.');
                  return;
                }
                Navigator.of(ctx).pop(trimmed);
              },
              child: const Text('Cancel order'),
            ),
          ],
        ),
      ),
    );
    reasonController.dispose();

    if (reason == null || !mounted) return;
    try {
      await controller.cancelOrder(reason);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Order cancelled.')),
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
    ref.listen<NotificationsState>(notificationsControllerProvider, (_, next) {
      final role = ref.read(authControllerProvider).session?.role;
      var shouldReload = false;
      for (final item in next.items) {
        final isNew = _seenNotificationIds.add(item.id);
        if (!isNew) continue;
        if (shouldRefreshCustomerOrderForNotification(
          currentOrderId: widget.orderId,
          role: role,
          title: item.title,
          notificationOrderId: item.orderId,
        )) {
          shouldReload = true;
        }
      }
      if (shouldReload) {
        ref
            .read(
              customerOrderDetailControllerProvider(widget.orderId).notifier,
            )
            .load(silent: true);
      }
    });

    final state =
        ref.watch(customerOrderDetailControllerProvider(widget.orderId));
    final controller = ref
        .read(customerOrderDetailControllerProvider(widget.orderId).notifier);

    final overlayLoading = state.isSubmittingCancel ||
        state.paymentPhase == PaymentUiPhase.starting ||
        state.paymentPhase == PaymentUiPhase.confirming;
    final overlayMessage = state.paymentPhase == PaymentUiPhase.confirming
        ? 'Confirming your payment'
        : state.paymentPhase == PaymentUiPhase.starting
            ? 'Starting Paystack checkout...'
            : 'Cancelling order...';

    return Scaffold(
      appBar: AppBar(title: const Text('Order details')),
      body: LoadingOverlay(
        isLoading: overlayLoading,
        message: overlayMessage,
        child: _buildBody(state, controller),
      ),
    );
  }

  Widget _buildBody(
    CustomerOrderDetailState state,
    CustomerOrderDetailController controller,
  ) {
    if (state.error != null && state.detail == null) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && state.detail == null) {
      return const RingTLoadingView(message: 'Loading order...');
    }

    final detail = state.detail;
    final timeline = state.timeline;
    if (detail == null || timeline == null) {
      return const EmptyStateView(
        icon: Icons.receipt_long_outlined,
        title: 'Order unavailable',
        message: 'We could not load this order right now.',
      );
    }

    final status = timeline.status;
    final canCancel = timeline.nextActions.contains(OrderStatus.cancelled);
    final trimmedNote = detail.notes?.trim() ?? '';

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          _OrderStatusHeader(detail: detail, status: status),
          if (state.paymentPhase == PaymentUiPhase.succeeded &&
              state.paymentMessage != null) ...[
            const SizedBox(height: 12),
            _PaymentResultBanner(
              key: const Key('payment_succeeded_banner'),
              icon: Icons.check_circle_outline_rounded,
              color: AppColors.success,
              backgroundColor: AppColors.success.withValues(alpha: 0.1),
              message: state.paymentMessage!,
            ),
          ] else if (state.paymentPhase == PaymentUiPhase.failed &&
              state.paymentMessage != null) ...[
            const SizedBox(height: 12),
            _PaymentResultBanner(
              key: const Key('payment_failed_banner'),
              icon: Icons.error_outline,
              color: AppColors.error,
              backgroundColor: AppColors.errorSurface,
              message: state.paymentMessage!,
              actionLabel: status == OrderStatus.accepted ? 'Try again' : null,
              onAction: status == OrderStatus.accepted
                  ? () => _pay(controller)
                  : null,
            ),
          ] else if (state.paymentPhase == PaymentUiPhase.timedOut &&
              state.paymentMessage != null) ...[
            const SizedBox(height: 12),
            _PaymentResultBanner(
              key: const Key('payment_timeout_banner'),
              icon: Icons.hourglass_bottom_outlined,
              color: AppColors.gold,
              backgroundColor: AppColors.champagne.withValues(alpha: 0.22),
              message: state.paymentMessage!,
              actionLabel: 'Check again',
              actionKey: const Key('check_payment_again_button'),
              onAction: controller.checkActivePaymentAgain,
            ),
          ],
          if (status == OrderStatus.placed) ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.22),
                borderRadius: BorderRadius.circular(14),
                border: Border.all(
                  color: AppColors.gold.withValues(alpha: 0.5),
                ),
              ),
              child: Row(
                children: [
                  const Icon(
                    Icons.schedule_outlined,
                    size: 20,
                    color: AppColors.oxblood,
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      'Waiting for the tailor to accept.',
                      style: AppTextStyles.body(
                        fontSize: 13.5,
                        color: AppColors.ink,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
          if (status == OrderStatus.accepted) ...[
            const SizedBox(height: 14),
            TailorFitPrimaryButton(
              key: const Key('pay_order_button'),
              label:
                  'Pay ${CurrencyFormatter.formatNaira(detail.payableTotalMinor)}',
              isLoading: state.isPaymentBusy,
              onPressed: state.isPaymentBusy ? null : () => _pay(controller),
            ),
          ],
          if (canCancel) ...[
            const SizedBox(height: 10),
            OutlinedButton(
              key: const Key('cancel_order_button'),
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.error,
                side: const BorderSide(color: AppColors.error),
                minimumSize: const Size(double.infinity, 48),
              ),
              onPressed: state.isSubmittingCancel || state.isPaymentBusy
                  ? null
                  : () => _cancelOrder(controller),
              child: const Text('Cancel order'),
            ),
          ],
          if (detail.charges != null) ...[
            const SizedBox(height: 14),
            OrderChargesSummaryCard(
              charges: detail.charges!,
              title: 'Charges',
            ),
          ],
          const SizedBox(height: 14),
          _DeliveryDetailsCard(detail: detail),
          if (trimmedNote.isNotEmpty) ...[
            const SizedBox(height: 14),
            Card(
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Your note to the tailor',
                      style: AppTextStyles.heading(fontSize: 17),
                    ),
                    const SizedBox(height: 6),
                    Text(trimmedNote, style: AppTextStyles.body(fontSize: 14)),
                  ],
                ),
              ),
            ),
          ],
          if (detail.cancellationTermsAcceptedAtUtc != null) ...[
            const SizedBox(height: 14),
            Card(
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(14),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Icon(
                      Icons.verified_user_outlined,
                      size: 18,
                      color: AppColors.muted,
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        'No-cancellation terms accepted on ${_formatDateTime(detail.cancellationTermsAcceptedAtUtc!.toLocal())}.',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.muted,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _OrderStatusHeader extends StatelessWidget {
  final CustomerOrderDetail detail;
  final OrderStatus status;

  const _OrderStatusHeader({
    required this.detail,
    required this.status,
  });

  String _customerStatusLabel(OrderStatus status) => switch (status) {
        OrderStatus.placed => 'Waiting for tailor',
        OrderStatus.accepted => 'Accepted — ready to pay',
        OrderStatus.paid => 'Paid',
        _ => status.plainLabel,
      };

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Text(
                    detail.title,
                    style: AppTextStyles.heading(fontSize: 22),
                  ),
                ),
                const SizedBox(width: 12),
                Text(
                  CurrencyFormatter.formatNaira(detail.payableTotalMinor),
                  style: AppTextStyles.label(
                    color: AppColors.oxblood,
                    fontSize: 16,
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.3),
                borderRadius: BorderRadius.circular(20),
              ),
              child: Text(
                _customerStatusLabel(status),
                style: AppTextStyles.label(
                  color: AppColors.oxblood,
                  fontSize: 12.5,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _DeliveryDetailsCard extends StatelessWidget {
  final CustomerOrderDetail detail;

  const _DeliveryDetailsCard({required this.detail});

  @override
  Widget build(BuildContext context) {
    final methodLabel = detail.deliveryMethod == DeliveryMethod.delivery
        ? 'TailorFit rider delivery'
        : 'Collect from tailor';

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Delivery', style: AppTextStyles.heading(fontSize: 17)),
            const SizedBox(height: 8),
            Row(
              children: [
                Icon(
                  detail.deliveryMethod == DeliveryMethod.delivery
                      ? Icons.local_shipping_outlined
                      : Icons.storefront_outlined,
                  size: 16,
                  color: AppColors.muted,
                ),
                const SizedBox(width: 6),
                Text(methodLabel, style: AppTextStyles.body(fontSize: 14)),
              ],
            ),
            if (detail.deliveryAddress != null) ...[
              const SizedBox(height: 10),
              Text(
                detail.deliveryMethod == DeliveryMethod.delivery
                    ? 'Delivery address'
                    : 'Contact address',
                style: AppTextStyles.label(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                detail.deliveryAddress!.formattedSummary,
                style: AppTextStyles.body(fontSize: 13.5),
              ),
              if (detail.deliveryAddress!.phoneNumber.trim().isNotEmpty)
                Text(
                  detail.deliveryAddress!.phoneNumber.trim(),
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
            ],
            if (detail.deliveryMethod == DeliveryMethod.delivery &&
                detail.materialPickupAddress != null) ...[
              const SizedBox(height: 10),
              Text(
                'Fabric pickup address',
                style: AppTextStyles.label(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                detail.materialPickupAddress!.formattedSummary,
                style: AppTextStyles.body(fontSize: 13.5),
              ),
              if (detail.materialPickupAddress!.phoneNumber.trim().isNotEmpty)
                Text(
                  detail.materialPickupAddress!.phoneNumber.trim(),
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
            ],
          ],
        ),
      ),
    );
  }
}

class _PaymentResultBanner extends StatelessWidget {
  final IconData icon;
  final Color color;
  final Color backgroundColor;
  final String message;
  final String? actionLabel;
  final Key? actionKey;
  final VoidCallback? onAction;

  const _PaymentResultBanner({
    super.key,
    required this.icon,
    required this.color,
    required this.backgroundColor,
    required this.message,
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
        color: backgroundColor,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: color.withValues(alpha: 0.4)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(icon, size: 18, color: color),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  message,
                  style: AppTextStyles.body(
                    fontSize: 13.5,
                    color: AppColors.ink,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
            ],
          ),
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: 10),
            OutlinedButton(
              key: actionKey,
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
