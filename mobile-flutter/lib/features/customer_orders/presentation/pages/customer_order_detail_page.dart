import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/order_photo_card.dart';
import '../../../../shared/widgets/fabric_return_card.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/report_item_claim_sheet.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../checkout/presentation/widgets/order_charges_summary_card.dart';
import '../../../design_ideas/presentation/widgets/design_spec_widgets.dart';
import '../../../measure/presentation/state/measure_providers.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../reviews/presentation/widgets/order_review_card.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../../tailor_orders/presentation/widgets/order_lengths_card.dart';
import '../../domain/services/customer_order_stepper.dart';
import '../state/customer_order_providers.dart';
import '../widgets/handover_code_cards.dart';
import '../widgets/live_tracking_section.dart';
import '../widgets/order_stepper_card.dart';
import '../widgets/order_timeline_card.dart';

/// Feature flag for the upcoming order rating flow (backend reviews API pending).
const bool kEnableOrderRatings = false;

/// Customer order detail page (`/customer/orders/:orderId`) with progress
/// stepper, live rider tracking, handover code, Paystack checkout,
/// post-delivery actions, charges breakdown, and full timeline.
class CustomerOrderDetailPage extends ConsumerStatefulWidget {
  final String orderId;
  final DateTime Function()? nowProvider;

  const CustomerOrderDetailPage({
    super.key,
    required this.orderId,
    this.nowProvider,
  });

  @override
  ConsumerState<CustomerOrderDetailPage> createState() =>
      _CustomerOrderDetailPageState();
}

class _CustomerOrderDetailPageState
    extends ConsumerState<CustomerOrderDetailPage> with WidgetsBindingObserver {
  StreamSubscription<RemoteMessage>? _fcmSub;
  final Set<String> _seenNotificationIds = <String>{};

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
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
        if (!mounted) return;
        final controller = ref.read(
          customerOrderDetailControllerProvider(widget.orderId).notifier,
        );
        if (shouldRefreshCustomerOrderForNotification(
          currentOrderId: widget.orderId,
          role: role,
          title: title,
          notificationOrderId: notificationOrderId,
        )) {
          controller.load(silent: true);
        } else if (NotificationRouteResolver.isCustomerTrackingRefreshTitle(
          title,
          role,
        )) {
          controller.refreshTracking();
        }
      });
    } catch (_) {
      // Firebase is optional in local/widget-test environments.
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && mounted) {
      ref
          .read(customerOrderDetailControllerProvider(widget.orderId).notifier)
          .load(silent: true);
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _fcmSub?.cancel();
    super.dispose();
  }

  Future<void> _pay(CustomerOrderDetailController controller) async {
    final checkout = await controller.startPayment();
    if (!mounted || checkout == null) return;

    final launcher = ref.read(paystackCheckoutLauncherProvider);
    try {
      await launcher(
        context,
        authorizationUrl: checkout.authorizationUrl,
        callbackUrl: controller.paymentCallbackUrl,
      );
    } catch (_) {
      controller.failPaymentLaunch(
        'Could not open the payment page. Please try again.',
      );
      return;
    }
    if (!mounted) return;

    // Never trust the web view redirect; always confirm via GET /api/payments/{ref}.
    await controller.confirmPayment(checkout.reference);
  }

  DateTime _now() => (widget.nowProvider ?? DateTime.now)();

  Future<void> _answerExtension(
    CustomerOrderDetailController controller,
    CompletionExtension extension, {
    required bool accept,
  }) async {
    if (!accept) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            'Keep original date?',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            'The tailor must finish by ${_formatDateOnly(extension.previousDate)}.',
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              key: const Key('confirm_keep_original_date_button'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.oxblood,
                foregroundColor: AppColors.champagne,
              ),
              onPressed: () => Navigator.of(ctx).pop(true),
              child: const Text('Keep original date'),
            ),
          ],
        ),
      );
      if (confirmed != true || !mounted) return;
    }
    try {
      await controller.answerExtension(accept: accept);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            accept
                ? 'New completion date accepted.'
                : 'Original completion date kept.',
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

  Future<void> _cancelLateOrder(
    CustomerOrderDetailController controller,
  ) async {
    final reason = await _promptReasonDialog(
      title: 'Cancel for a full refund',
      subtitle:
          "You'll get everything you paid back. If your tailor has your fabric, it comes back in the state it is in now, so it may already be cut or partly sewn.",
      fieldKey: const Key('cancel_late_order_reason_field'),
      confirmKey: const Key('confirm_cancel_late_order_button'),
      confirmLabel: 'Cancel for a full refund',
      cancelLabel: 'Keep waiting',
      destructive: true,
    );
    if (reason == null || !mounted) return;
    try {
      await controller.cancelOrder(reason);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Order cancelled. Your full refund is on the way.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _pickRescheduleTime(
    CustomerOrderDetailController controller,
    TripTracking trip,
  ) async {
    final now = _now();
    final chosen = await showModalBottomSheet<DateTime?>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.card,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => _RescheduleTripSheet(
        now: now,
        isMaterialPickup: trip.kind == TripKind.materialPickup,
      ),
    );
    if (chosen == null || !mounted) return;
    try {
      final tracking = await controller.rescheduleTrip(
        startAtUtc: chosen.toUtc(),
      );
      if (!mounted) return;
      DateTime? searchStarts;
      for (final updated in tracking.trips) {
        if (updated.searchStartsAtUtc != null) {
          searchStarts = updated.searchStartsAtUtc;
        }
      }
      final msg = searchStarts != null
          ? 'Rider search starts at ${_formatDateTime(searchStarts.toLocal())}'
          : 'New rider time saved.';
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(msg)),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _reportItemClaim(
    CustomerOrderDetailController controller,
  ) async {
    await showReportItemClaimSheet(
      context,
      onSubmit: (request) => controller.fileClaim(request),
    );
  }

  Future<void> _cancelOrder(CustomerOrderDetailController controller) async {
    final reason = await _promptReasonDialog(
      title: 'Cancel order',
      subtitle: 'Tell us why you want to cancel this order.',
      fieldKey: const Key('cancel_order_reason_field'),
      confirmKey: const Key('confirm_cancel_order_button'),
      confirmLabel: 'Cancel order',
      cancelLabel: 'Keep order',
      destructive: true,
    );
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

  Future<void> _confirmReceipt(CustomerOrderDetailController controller) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Confirm receipt?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          'This releases payment to your tailor.',
          style: AppTextStyles.body(fontSize: 14),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Not yet'),
          ),
          FilledButton(
            key: const Key('confirm_receipt_dialog_button'),
            style: FilledButton.styleFrom(
              backgroundColor: AppColors.oxblood,
              foregroundColor: AppColors.champagne,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Confirm receipt'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;
    try {
      await controller.confirmReceipt();
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Receipt confirmed. Order completed.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _askForChanges(CustomerOrderDetailController controller) async {
    final reason = await _promptReasonDialog(
      title: 'Request a remake',
      subtitle:
          'Describe the adjustments needed so your tailor can rework the garment.',
      fieldKey: const Key('rework_reason_field'),
      confirmKey: const Key('confirm_rework_button'),
      confirmLabel: 'Request a remake',
      cancelLabel: 'Cancel',
    );
    if (reason == null || !mounted) return;
    try {
      await controller.requestRework(reason);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Remake request sent to your tailor.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _reportProblem(CustomerOrderDetailController controller) async {
    final reason = await _promptReasonDialog(
      title: 'Report a problem',
      subtitle:
          'Your order pauses while our support team looks into it. Tell us what went wrong.',
      fieldKey: const Key('dispute_reason_field'),
      confirmKey: const Key('confirm_dispute_button'),
      confirmLabel: 'Report problem',
      cancelLabel: 'Cancel',
      destructive: true,
    );
    if (reason == null || !mounted) return;
    try {
      await controller.reportProblem(reason);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Problem reported. Our support team will follow up.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _reportUnfinished(
    CustomerOrderDetailController controller,
  ) async {
    final reason = await _promptReasonDialog(
      title: "This isn't finished",
      subtitle:
          "Tell us what is missing in your tailor's photo. TailorFit Support checks it, then either refunds you in full or sends it back to your tailor to finish.",
      fieldKey: const Key('unfinished_reason_field'),
      confirmKey: const Key('confirm_unfinished_button'),
      confirmLabel: 'Send to support',
      cancelLabel: 'Cancel',
      destructive: true,
    );
    if (reason == null || !mounted) return;
    try {
      await controller.reportProblem("This isn't finished: $reason");
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Sent. Our support team will check the photo.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _getHelp(CustomerOrderDetailController controller) async {
    final result = await showDialog<({String subject, String description})>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _SupportTicketDialog(),
    );

    if (result == null || !mounted) return;
    try {
      await controller.createSupportTicket(
        subject: result.subject,
        description: result.description,
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Support request sent.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<String?> _promptReasonDialog({
    required String title,
    required String subtitle,
    required Key fieldKey,
    required Key confirmKey,
    required String confirmLabel,
    required String cancelLabel,
    bool destructive = false,
  }) {
    return showDialog<String>(
      context: context,
      barrierDismissible: false,
      builder: (_) => _ReasonInputDialog(
        title: title,
        subtitle: subtitle,
        fieldKey: fieldKey,
        confirmKey: confirmKey,
        confirmLabel: confirmLabel,
        cancelLabel: cancelLabel,
        destructive: destructive,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NotificationsState>(notificationsControllerProvider, (_, next) {
      final role = ref.read(authControllerProvider).session?.role;
      var shouldReload = false;
      var shouldRefreshTracking = false;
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
        if (NotificationRouteResolver.isCustomerTrackingRefreshTitle(
          item.title,
          role,
        )) {
          final matchesThisOrder = item.orderId == null ||
              item.orderId!.trim().isEmpty ||
              item.orderId!.trim() == widget.orderId;
          if (matchesThisOrder) {
            shouldRefreshTracking = true;
          }
        }
      }
      final controller = ref.read(
        customerOrderDetailControllerProvider(widget.orderId).notifier,
      );
      if (shouldReload) {
        controller.load(silent: true);
      } else if (shouldRefreshTracking) {
        controller.refreshTracking();
      }
    });

    final state =
        ref.watch(customerOrderDetailControllerProvider(widget.orderId));
    final controller = ref
        .read(customerOrderDetailControllerProvider(widget.orderId).notifier);

    final overlayLoading = state.isActionBusy ||
        state.paymentPhase == PaymentUiPhase.starting ||
        state.paymentPhase == PaymentUiPhase.confirming;
    final overlayMessage = state.paymentPhase == PaymentUiPhase.confirming
        ? 'Confirming your payment'
        : state.paymentPhase == PaymentUiPhase.starting
            ? 'Starting Paystack checkout...'
            : state.isSubmittingCancel
                ? 'Cancelling order...'
                : 'Updating order...';

    return Scaffold(
      appBar: AppBar(
        title: const Text('Order details'),
        actions: [
          PopupMenuButton<String>(
            key: const Key('order_menu_button'),
            onSelected: (value) {
              if (value == 'claim') {
                _reportItemClaim(controller);
              }
            },
            itemBuilder: (_) => const [
              PopupMenuItem<String>(
                key: Key('order_menu_report_claim'),
                value: 'claim',
                child: Text('Report lost or damaged item'),
              ),
            ],
          ),
        ],
      ),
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
    final exceptions = timeline.exceptions ?? detail.exceptions;
    final canCancel = timeline.nextActions.contains(OrderStatus.cancelled);
    final canRequestRework = timeline.nextActions.contains(OrderStatus.rework);
    final isMakingStage = status == OrderStatus.timelineIssued ||
        status == OrderStatus.cutting ||
        status == OrderStatus.sewing ||
        status == OrderStatus.fittingQc;
    final showLateBanner =
        exceptions?.lateSinceUtc != null && (isMakingStage || canCancel);
    final allowRemake = canRequestRework &&
        (exceptions == null || exceptions.canRequestRemakeAt(_now().toUtc()));
    final canDispute = timeline.nextActions.contains(OrderStatus.disputed);
    final canReportUnfinished = canDispute &&
        status == OrderStatus.readyForPickup &&
        exceptions?.finishedLate == true;
    final showNoCancelNotice = !canCancel &&
        !showLateBanner &&
        timeline.tailorHasFabric &&
        status != OrderStatus.completed &&
        status != OrderStatus.cancelled;
    final trimmedNote = detail.notes?.trim() ?? '';

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          _OrderStatusHeader(
            detail: detail,
            status: status,
            exceptions: exceptions,
          ),
          if (exceptions?.extension != null) ...[
            const SizedBox(height: 12),
            _ExtensionRequestCard(
              extension: exceptions!.extension!,
              isBusy: state.isActionBusy,
              onAccept: () => _answerExtension(
                controller,
                exceptions.extension!,
                accept: true,
              ),
              onKeepOriginal: () => _answerExtension(
                controller,
                exceptions.extension!,
                accept: false,
              ),
            ),
          ],
          if (showLateBanner) ...[
            const SizedBox(height: 12),
            _LateOrderBanner(
              lateSinceUtc: exceptions!.lateSinceUtc!,
              dateWasSet: detail.completionDate != null,
              isBusy: state.isActionBusy,
              onCancelForFullRefund: () => _cancelLateOrder(controller),
            ),
          ],
          if (exceptions?.fabricReturn case final fabricReturn?) ...[
            const SizedBox(height: 12),
            FabricReturnCard(
              fabricReturn: fabricReturn,
              dueLabel: _formatDateTime(fabricReturn.dueAtUtc.toLocal()),
            ),
          ],
          if (timeline.photos
              .any((p) => p.kind == OrderPhotoKind.fabricReturn)) ...[
            const SizedBox(height: 12),
            OrderPhotoCard(
              photos: timeline.photos,
              kind: OrderPhotoKind.fabricReturn,
              title: 'Your fabric at the workshop',
              note: 'Taken by your tailor before a rider collects it.',
            ),
          ],
          if (timeline.photos.any((p) => p.kind == OrderPhotoKind.ready)) ...[
            const SizedBox(height: 12),
            OrderPhotoCard(
              photos: timeline.photos,
              kind: OrderPhotoKind.ready,
              title: 'Your finished garment',
              note: 'Taken by your tailor when they marked it ready.',
            ),
          ],
          if (canReportUnfinished) ...[
            const SizedBox(height: 12),
            OutlinedButton.icon(
              key: const Key('report_unfinished_button'),
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.error,
                side: const BorderSide(color: AppColors.error),
                minimumSize: const Size(double.infinity, 46),
              ),
              onPressed: state.isActionBusy
                  ? null
                  : () => _reportUnfinished(controller),
              icon: const Icon(Icons.flag_outlined, size: 18),
              label: const Text("This isn't finished"),
            ),
          ],
          if (detail.designSpec != null) ...[
            const SizedBox(height: 12),
            DesignSpecCard(spec: detail.designSpec!),
          ],
          if (detail.lengths != null) ...[
            const SizedBox(height: 12),
            OrderLengthsCard(
              lengths: detail.lengths!,
              unit: ref.watch(measurementUnitProvider),
            ),
          ],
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
          if (detail.hasGiftCredit &&
              (status == OrderStatus.placed ||
                  status == OrderStatus.accepted)) ...[
            const SizedBox(height: 14),
            Container(
              key: const Key('order_gift_credit_banner'),
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.25),
                borderRadius: BorderRadius.circular(14),
                border: Border.all(color: AppColors.gold),
              ),
              child: Row(
                children: [
                  const Icon(
                    Icons.card_giftcard_outlined,
                    size: 20,
                    color: AppColors.gold,
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      detail.amountDueMinor == 0
                          ? '${detail.giftPayerName ?? 'A friend'} gifted ${CurrencyFormatter.formatNaira(detail.giftCreditMinor!)} for this order — it covers the full amount once accepted.'
                          : '${detail.giftPayerName ?? 'A friend'} gifted ${CurrencyFormatter.formatNaira(detail.giftCreditMinor!)} toward this order. Remaining balance: ${CurrencyFormatter.formatNaira(detail.amountDueMinor)}.',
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
              label: detail.hasGiftCredit
                  ? 'Pay balance (${CurrencyFormatter.formatNaira(detail.amountDueMinor)})'
                  : 'Pay ${CurrencyFormatter.formatNaira(detail.payableTotalMinor)}',
              isLoading: state.isPaymentBusy,
              onPressed: state.isPaymentBusy ? null : () => _pay(controller),
            ),
          ],
          if (timeline.collection case final collection?) ...[
            const SizedBox(height: 14),
            if (!collection.codeRequired)
              const HandoverCodeOffBanner(
                key: Key('collection_code_off_banner'),
              )
            else if (collection.code case final code?)
              HandoverCodeCard(
                key: const Key('collection_code_card'),
                title: 'Your collection code: $code',
                advice:
                    'Read it out to your tailor only when you have the garment in your hands. Never share it by message or phone.',
              ),
          ],
          if (status == OrderStatus.delivered) ...[
            const SizedBox(height: 14),
            _AfterDeliveryCard(
              canRequestRework: allowRemake,
              remakesLeft: exceptions?.remakesLeft,
              remakeAllowedUntilUtc: exceptions?.remakeAllowedUntilUtc,
              isRiderDelivery:
                  detail.deliveryMethod == DeliveryMethod.delivery,
              isBusy: state.isActionBusy,
              onConfirmReceipt: () => _confirmReceipt(controller),
              onAskForChanges: () => _askForChanges(controller),
            ),
          ],
          if (detail.deliveryMethod == DeliveryMethod.delivery &&
              state.tracking != null &&
              state.tracking!.trips.isNotEmpty) ...[
            const SizedBox(height: 14),
            LiveTrackingSection(
              detail: detail,
              tracking: state.tracking!,
              isBusy: state.isActionBusy,
              onRescheduleTrip: (trip) =>
                  _pickRescheduleTime(controller, trip),
            ),
          ],
          const SizedBox(height: 14),
          OrderStepperCard(detail: detail),
          if (status == OrderStatus.delivered ||
              status == OrderStatus.completed) ...[
            const SizedBox(height: 14),
            OrderReviewCard(
              orderId: detail.orderId,
              designId: detail.designId,
            ),
          ],
          if (canCancel && !showLateBanner) ...[
            const SizedBox(height: 12),
            OutlinedButton(
              key: const Key('cancel_order_button'),
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.error,
                side: const BorderSide(color: AppColors.error),
                minimumSize: const Size(double.infinity, 48),
              ),
              onPressed: state.isActionBusy || state.isPaymentBusy
                  ? null
                  : () => _cancelOrder(controller),
              child: const Text('Cancel order'),
            ),
          ] else if (showNoCancelNotice) ...[
            const SizedBox(height: 12),
            Container(
              key: const Key('order_cannot_cancel_notice'),
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppColors.ivory,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: AppColors.border),
              ),
              child: Text(
                "This order can't be cancelled any more (you agreed to this at checkout)",
                style: AppTextStyles.body(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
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
          const SizedBox(height: 14),
          OrderTimelineCard(
            events: timeline.events,
            deliveryMethod: detail.deliveryMethod,
          ),
          const SizedBox(height: 14),
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    'Need help?',
                    style: AppTextStyles.heading(fontSize: 17),
                  ),
                  const SizedBox(height: 10),
                  if (canDispute) ...[
                    OutlinedButton.icon(
                      key: const Key('report_problem_button'),
                      style: OutlinedButton.styleFrom(
                        foregroundColor: AppColors.error,
                        side: const BorderSide(color: AppColors.error),
                        minimumSize: const Size(double.infinity, 46),
                      ),
                      onPressed: state.isActionBusy
                          ? null
                          : () => _reportProblem(controller),
                      icon: const Icon(Icons.flag_outlined, size: 18),
                      label: const Text('Report a problem'),
                    ),
                    const SizedBox(height: 10),
                  ],
                  OutlinedButton.icon(
                    key: const Key('report_claim_button'),
                    style: OutlinedButton.styleFrom(
                      foregroundColor: AppColors.error,
                      side: const BorderSide(color: AppColors.error),
                      minimumSize: const Size(double.infinity, 46),
                    ),
                    onPressed: state.isActionBusy
                        ? null
                        : () => _reportItemClaim(controller),
                    icon: const Icon(Icons.report_problem_outlined, size: 18),
                    label: const Text('Report lost or damaged item'),
                  ),
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    key: const Key('get_help_button'),
                    style: OutlinedButton.styleFrom(
                      foregroundColor: AppColors.oxblood,
                      side: const BorderSide(color: AppColors.border),
                      minimumSize: const Size(double.infinity, 46),
                    ),
                    onPressed:
                        state.isActionBusy ? null : () => _getHelp(controller),
                    icon: const Icon(Icons.support_agent_outlined, size: 18),
                    label: const Text('Get help'),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _AfterDeliveryCard extends StatelessWidget {
  final bool canRequestRework;
  final int? remakesLeft;
  final DateTime? remakeAllowedUntilUtc;
  final bool isRiderDelivery;
  final bool isBusy;
  final VoidCallback onConfirmReceipt;
  final VoidCallback onAskForChanges;

  const _AfterDeliveryCard({
    required this.canRequestRework,
    this.remakesLeft,
    this.remakeAllowedUntilUtc,
    this.isRiderDelivery = true,
    required this.isBusy,
    required this.onConfirmReceipt,
    required this.onAskForChanges,
  });

  @override
  Widget build(BuildContext context) {
    final left = remakesLeft;
    final until = remakeAllowedUntilUtc;
    final remakeSummary = left != null
        ? (until != null
            ? '$left of 2 remakes left · until ${_formatDateOnly(until.toLocal())}'
            : '$left of 2 remakes left')
        : null;

    return Card(
      key: const Key('after_delivery_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'Check your garment',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 10),
            TailorFitPrimaryButton(
              key: const Key('confirm_receipt_button'),
              label: "I've got it, all good",
              isLoading: isBusy,
              onPressed: isBusy ? null : onConfirmReceipt,
            ),
            if (canRequestRework) ...[
              const SizedBox(height: 10),
              OutlinedButton(
                key: const Key('ask_for_changes_button'),
                style: OutlinedButton.styleFrom(
                  foregroundColor: AppColors.oxblood,
                  side: const BorderSide(color: AppColors.oxblood),
                  minimumSize: const Size(double.infinity, 48),
                ),
                onPressed: isBusy ? null : onAskForChanges,
                child: const Text('Request a remake'),
              ),
              if (remakeSummary != null) ...[
                const SizedBox(height: 6),
                Text(
                  remakeSummary,
                  key: const Key('remake_allowance_text'),
                  style: AppTextStyles.label(
                    fontSize: 12.5,
                    color: AppColors.oxblood,
                  ),
                ),
              ],
              if (isRiderDelivery) ...[
                const SizedBox(height: 4),
                Text(
                  'A rider will collect the garment.',
                  key: const Key('remake_rider_note'),
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ],
            const SizedBox(height: 10),
            Text(
              "If you don't respond, the order completes by itself after 3 days.",
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}

class _OrderStatusHeader extends StatelessWidget {
  final CustomerOrderDetail detail;
  final OrderStatus status;
  final OrderExceptions? exceptions;

  const _OrderStatusHeader({
    required this.detail,
    required this.status,
    this.exceptions,
  });

  String _customerStatusLabel(OrderStatus status) => switch (status) {
        OrderStatus.placed => 'Waiting for tailor',
        OrderStatus.accepted => 'Accepted — ready to pay',
        _ => customerOrderStatusLabel(
            status,
            deliveryMethod: detail.deliveryMethod,
          ),
      };

  @override
  Widget build(BuildContext context) {
    final hasMovedDate = exceptions != null &&
        exceptions!.hasMovedCompletionDate(detail.completionDate);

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
            if (detail.completionDate != null) ...[
              const SizedBox(height: 10),
              Row(
                children: [
                  const Icon(
                    Icons.event_available_outlined,
                    size: 16,
                    color: AppColors.gold,
                  ),
                  const SizedBox(width: 6),
                  Expanded(
                    child: Text(
                      hasMovedDate
                          ? 'Completion date: ${_formatDateOnly(detail.completionDate!)} · Originally ${_formatDateOnly(exceptions!.originalCompletionDate!)}'
                          : 'Completion date: ${_formatDateOnly(detail.completionDate!)}',
                      key: const Key('customer_completion_date_text'),
                      style: AppTextStyles.body(
                        fontSize: 13.5,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ),
                ],
              ),
            ],
            if (exceptions?.remakeDueDate case final remakeDue?) ...[
              const SizedBox(height: 6),
              Text(
                'Your remake should be ready by ${_formatDateOnly(remakeDue)}',
                key: const Key('customer_remake_due_text'),
                style: AppTextStyles.label(
                  fontSize: 13.5,
                  color: AppColors.oxblood,
                ),
              ),
            ],
            if (exceptions?.cancelledForLateTailor == true) ...[
              const SizedBox(height: 8),
              Text(
                'Cancelled for late tailor · Full refund',
                key: const Key('cancelled_for_late_tailor_badge'),
                style: AppTextStyles.label(
                  fontSize: 12.5,
                  color: AppColors.error,
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _ExtensionRequestCard extends StatelessWidget {
  final CompletionExtension extension;
  final bool isBusy;
  final VoidCallback onAccept;
  final VoidCallback onKeepOriginal;

  const _ExtensionRequestCard({
    required this.extension,
    required this.isBusy,
    required this.onAccept,
    required this.onKeepOriginal,
  });

  @override
  Widget build(BuildContext context) {
    final prev = _formatDateOnly(extension.previousDate);
    final req = _formatDateOnly(extension.requestedDate);

    if (extension.status == ExtensionStatus.pending) {
      return Card(
        key: const Key('customer_extension_request_card'),
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: BorderSide(color: AppColors.gold.withValues(alpha: 0.7)),
        ),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  const Icon(
                    Icons.schedule_outlined,
                    size: 20,
                    color: AppColors.oxblood,
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      'Date change request',
                      style: AppTextStyles.heading(fontSize: 18),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Text(
                'Your tailor asks to move the date from $prev to $req',
                style: AppTextStyles.body(
                  fontSize: 14,
                  fontWeight: FontWeight.w600,
                  color: AppColors.ink,
                ),
              ),
              if (extension.reason.trim().isNotEmpty) ...[
                const SizedBox(height: 6),
                Text(
                  extension.reason.trim(),
                  style: AppTextStyles.body(
                    fontSize: 13.5,
                    color: AppColors.muted,
                  ),
                ),
              ],
              const SizedBox(height: 14),
              TailorFitPrimaryButton(
                key: const Key('accept_extension_button'),
                label: 'Accept new date',
                isLoading: isBusy,
                onPressed: isBusy ? null : onAccept,
              ),
              const SizedBox(height: 8),
              OutlinedButton(
                key: const Key('reject_extension_button'),
                style: OutlinedButton.styleFrom(
                  foregroundColor: AppColors.oxblood,
                  side: const BorderSide(color: AppColors.oxblood),
                  minimumSize: const Size(double.infinity, 46),
                ),
                onPressed: isBusy ? null : onKeepOriginal,
                child: const Text('Keep original date'),
              ),
            ],
          ),
        ),
      );
    }

    final statusText = switch (extension.status) {
      ExtensionStatus.accepted =>
        'Extension accepted: moved from $prev to $req.',
      ExtensionStatus.rejected =>
        'Extension rejected: kept original date ($prev).',
      ExtensionStatus.lapsed =>
        'Extension request lapsed (the order moved on before an answer).',
      ExtensionStatus.pending => '',
    };

    return Container(
      key: Key('customer_extension_result_${extension.status.apiValue}'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.card,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.border),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(
            extension.status == ExtensionStatus.accepted
                ? Icons.check_circle_outline
                : Icons.info_outline,
            size: 18,
            color: extension.status == ExtensionStatus.accepted
                ? AppColors.success
                : AppColors.muted,
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              statusText,
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
          ),
        ],
      ),
    );
  }
}

class _LateOrderBanner extends StatelessWidget {
  final DateTime lateSinceUtc;

  /// False when the tailor never set a completion date.
  final bool dateWasSet;
  final bool isBusy;
  final VoidCallback onCancelForFullRefund;

  const _LateOrderBanner({
    required this.lateSinceUtc,
    required this.dateWasSet,
    required this.isBusy,
    required this.onCancelForFullRefund,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('customer_late_order_banner'),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.errorSurface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.error.withValues(alpha: 0.45)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(
                Icons.warning_amber_rounded,
                size: 20,
                color: AppColors.error,
              ),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  dateWasSet
                      ? 'Your tailor has missed the agreed date.'
                      : "Your tailor hasn't set a completion date.",
                  key: const Key('customer_late_order_title'),
                  style: AppTextStyles.label(
                    fontSize: 14,
                    color: AppColors.error,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            'Late since ${_formatDateTime(lateSinceUtc.toLocal())}. The choice is yours:\n'
            '• Keep waiting. You don\'t need to do anything.\n'
            '• Cancel for a full refund. If your tailor has your fabric, it comes back in the state it is in now, so it may already be cut.',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
          ),
          const SizedBox(height: 12),
          FilledButton(
            key: const Key('cancel_late_order_button'),
            style: FilledButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: AppColors.ivory,
              minimumSize: const Size(double.infinity, 46),
            ),
            onPressed: isBusy ? null : onCancelForFullRefund,
            child: const Text('Cancel for a full refund'),
          ),
        ],
      ),
    );
  }
}

class _RescheduleTripSheet extends StatefulWidget {
  final DateTime now;
  final bool isMaterialPickup;

  const _RescheduleTripSheet({
    required this.now,
    required this.isMaterialPickup,
  });

  @override
  State<_RescheduleTripSheet> createState() => _RescheduleTripSheetState();
}

class _RescheduleTripSheetState extends State<_RescheduleTripSheet> {
  late DateTime _selectedDateTime;

  @override
  void initState() {
    super.initState();
    _selectedDateTime = widget.now.add(const Duration(hours: 2));
  }

  Future<void> _pickDate() async {
    final first = DateTime(widget.now.year, widget.now.month, widget.now.day);
    final last = first.add(const Duration(days: 14));
    final picked = await showDatePicker(
      context: context,
      initialDate: _selectedDateTime.isAfter(last) ? last : _selectedDateTime,
      firstDate: first,
      lastDate: last,
    );
    if (picked == null || !mounted) return;
    setState(() {
      _selectedDateTime = DateTime(
        picked.year,
        picked.month,
        picked.day,
        _selectedDateTime.hour,
        _selectedDateTime.minute,
      );
    });
  }

  Future<void> _pickTime() async {
    final picked = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(_selectedDateTime),
    );
    if (picked == null || !mounted) return;
    setState(() {
      _selectedDateTime = DateTime(
        _selectedDateTime.year,
        _selectedDateTime.month,
        _selectedDateTime.day,
        picked.hour,
        picked.minute,
      );
    });
  }

  @override
  Widget build(BuildContext context) {
    final maxAllowed = widget.now.add(const Duration(days: 14));
    final clamped = _selectedDateTime.isAfter(maxAllowed)
        ? maxAllowed
        : _selectedDateTime;

    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 24),
      child: Column(
        key: const Key('reschedule_trip_sheet'),
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Center(
            child: Container(
              width: 40,
              height: 4,
              decoration: BoxDecoration(
                color: AppColors.border,
                borderRadius: BorderRadius.circular(2),
              ),
            ),
          ),
          const SizedBox(height: 14),
          Text(
            'Pick a new time',
            style: AppTextStyles.heading(fontSize: 21),
          ),
          const SizedBox(height: 6),
          Text(
            'Choose when we should look for a rider (from now up to 14 days ahead).',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
          ),
          if (widget.isMaterialPickup) ...[
            const SizedBox(height: 6),
            Text(
              '3 missed pickups cancel the order.',
              style: AppTextStyles.body(
                fontSize: 12.5,
                color: AppColors.error,
                fontWeight: FontWeight.w500,
              ),
            ),
          ],
          const SizedBox(height: 14),
          Row(
            children: [
              Expanded(
                child: OutlinedButton.icon(
                  key: const Key('reschedule_pick_date_button'),
                  onPressed: _pickDate,
                  icon: const Icon(Icons.calendar_today_outlined, size: 16),
                  label: Text(_formatDateOnly(clamped)),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: OutlinedButton.icon(
                  key: const Key('reschedule_pick_time_button'),
                  onPressed: _pickTime,
                  icon: const Icon(Icons.access_time_outlined, size: 16),
                  label: Text(
                    '${clamped.hour.toString().padLeft(2, '0')}:${clamped.minute.toString().padLeft(2, '0')}',
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 14),
          TailorFitPrimaryButton(
            key: const Key('confirm_reschedule_trip_button'),
            label: 'Confirm time',
            onPressed: () => Navigator.of(context).pop(clamped),
          ),
          const SizedBox(height: 8),
          OutlinedButton(
            key: const Key('reschedule_now_button'),
            onPressed: () => Navigator.of(context).pop(widget.now),
            child: const Text('Send a rider now'),
          ),
        ],
      ),
    );
  }
}

String _formatDateOnly(DateTime date) {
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

class _ReasonInputDialog extends StatefulWidget {
  final String title;
  final String subtitle;
  final Key fieldKey;
  final Key confirmKey;
  final String confirmLabel;
  final String cancelLabel;
  final bool destructive;

  const _ReasonInputDialog({
    required this.title,
    required this.subtitle,
    required this.fieldKey,
    required this.confirmKey,
    required this.confirmLabel,
    required this.cancelLabel,
    required this.destructive,
  });

  @override
  State<_ReasonInputDialog> createState() => _ReasonInputDialogState();
}

class _ReasonInputDialogState extends State<_ReasonInputDialog> {
  final TextEditingController _controller = TextEditingController();
  String? _errorText;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: Text(widget.title),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(widget.subtitle),
          const SizedBox(height: 12),
          TextField(
            key: widget.fieldKey,
            controller: _controller,
            maxLines: 3,
            maxLength: 500,
            decoration: InputDecoration(
              labelText: 'Reason',
              errorText: _errorText,
            ),
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: Text(widget.cancelLabel),
        ),
        FilledButton(
          key: widget.confirmKey,
          style: FilledButton.styleFrom(
            backgroundColor:
                widget.destructive ? AppColors.error : AppColors.oxblood,
            foregroundColor:
                widget.destructive ? AppColors.ivory : AppColors.champagne,
          ),
          onPressed: () {
            final trimmed = _controller.text.trim();
            if (trimmed.isEmpty) {
              setState(() => _errorText = 'Please provide a reason.');
              return;
            }
            Navigator.of(context).pop(trimmed);
          },
          child: Text(widget.confirmLabel),
        ),
      ],
    );
  }
}

class _SupportTicketDialog extends StatefulWidget {
  const _SupportTicketDialog();

  @override
  State<_SupportTicketDialog> createState() => _SupportTicketDialogState();
}

class _SupportTicketDialogState extends State<_SupportTicketDialog> {
  final TextEditingController _subjectController = TextEditingController();
  final TextEditingController _descriptionController = TextEditingController();
  String? _errorText;

  @override
  void dispose() {
    _subjectController.dispose();
    _descriptionController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Get help'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Text(
              'Send a message to TailorFit Support about this order.',
            ),
            const SizedBox(height: 12),
            TextField(
              key: const Key('support_subject_field'),
              controller: _subjectController,
              maxLength: 200,
              decoration: const InputDecoration(
                labelText: 'Subject',
              ),
            ),
            const SizedBox(height: 8),
            TextField(
              key: const Key('support_description_field'),
              controller: _descriptionController,
              maxLines: 3,
              maxLength: 2000,
              decoration: InputDecoration(
                labelText: 'How can we help?',
                errorText: _errorText,
              ),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('confirm_support_ticket_button'),
          style: FilledButton.styleFrom(
            backgroundColor: AppColors.oxblood,
            foregroundColor: AppColors.champagne,
          ),
          onPressed: () {
            final subject = _subjectController.text.trim();
            final description = _descriptionController.text.trim();
            if (subject.isEmpty || description.isEmpty) {
              setState(
                () => _errorText = 'Please enter a subject and details.',
              );
              return;
            }
            Navigator.of(context).pop((
              subject: subject,
              description: description,
            ));
          },
          child: const Text('Send'),
        ),
      ],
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
