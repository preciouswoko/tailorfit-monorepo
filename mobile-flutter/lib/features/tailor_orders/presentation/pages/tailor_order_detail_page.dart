import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/services/camera_photo_picker.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/fabric_return_card.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/order_photo_card.dart';
import '../../../../shared/widgets/report_item_claim_sheet.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../design_ideas/presentation/widgets/design_spec_widgets.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../../measure/presentation/widgets/estimate_badge.dart';
import '../../../measure/presentation/widgets/unit_toggle.dart';
import '../../../measure/presentation/widgets/unusual_measurements_notice.dart';
import '../../../notifications/presentation/state/notifications_provider.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../state/tailor_orders_providers.dart';
import '../widgets/collection_code_dialog.dart';
import '../widgets/order_design_photos_card.dart';
import '../widgets/order_lengths_card.dart';
import '../widgets/proof_photo_dialog.dart';

/// Tailor Order Detail: header, customer note, handover code + live rider ETA,
/// server-driven `nextActions` buttons, frozen 16-field measurement sheet, and
/// newest-first event timeline.
class TailorOrderDetailPage extends ConsumerStatefulWidget {
  final String orderId;
  final DateTime Function()? nowProvider;

  const TailorOrderDetailPage({
    super.key,
    required this.orderId,
    this.nowProvider,
  });

  @override
  ConsumerState<TailorOrderDetailPage> createState() =>
      _TailorOrderDetailPageState();
}

class _TailorOrderDetailPageState extends ConsumerState<TailorOrderDetailPage> {
  MeasurementUnit _unit = MeasurementUnit.cm;
  StreamSubscription<RemoteMessage>? _fcmSub;
  String? _lastSeenTrackingNotificationId;
  String? _postAcceptNotice;

  @override
  void initState() {
    super.initState();
    _attachTrackingPushListener();
  }

  void _attachTrackingPushListener() {
    try {
      _fcmSub = FirebaseMessaging.onMessage.listen((message) {
        final title =
            message.notification?.title ?? message.data['title']?.toString();
        final role = ref.read(authControllerProvider).session?.role;
        if (NotificationRouteResolver.isTrackingRefreshTitle(title, role) &&
            mounted) {
          ref
              .read(
                  tailorOrderDetailControllerProvider(widget.orderId).notifier)
              .refreshTracking();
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

  DateTime _now() => (widget.nowProvider ?? DateTime.now)();

  int _resolveDefaultTurnaroundDays(OrderDetail detail) {
    final designId = detail.designId;
    if (designId != null) {
      final designs = ref.read(tailorCatalogueControllerProvider).items;
      for (final d in designs) {
        if (d.designId == designId && d.turnaroundDays > 0) {
          return d.turnaroundDays.clamp(1, 365);
        }
      }
    }
    final profile = ref.read(tailorProfileProvider).valueOrNull;
    if (profile != null && profile.leadTimeDays > 0) {
      return profile.leadTimeDays.clamp(1, 365);
    }
    return 7;
  }

  Future<void> _handleAction(
    OrderDetail detail,
    OrderTimeline timeline,
    OrderStatus target,
  ) async {
    final spec = TailorTransitionActionSpec.forMove(
      currentStatus: timeline.status,
      target: target,
    );

    if (spec.requiresCompletionDate) {
      await _showCompletionDateDialog(detail, spec);
      return;
    }

    if (spec.requiresReason) {
      await _showReasonDialog(spec);
      return;
    }

    if (target == OrderStatus.delivered &&
        timeline.collection?.codeRequired == true) {
      final collected = await showDialog<bool>(
        context: context,
        barrierDismissible: false,
        builder: (_) => CollectionCodeDialog(orderId: widget.orderId),
      );
      if (mounted && collected == true) _onTransitionSuccess(spec);
      return;
    }

    if (target == OrderStatus.readyForPickup) {
      final marked = await _showProofPhotoDialog(
        title: spec.confirmTitle,
        message: spec.confirmMessage,
        confirmLabel: spec.buttonLabel,
        onSubmit: (controller, photo) => controller.markReady(photo),
      );
      if (mounted && marked) _onTransitionSuccess(spec);
      return;
    }

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(spec.confirmTitle),
        content: Text(spec.confirmMessage),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            key: const Key('confirm_transition_button'),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(spec.buttonLabel),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    await _executeTransition(
      OrderTransitionRequest(to: target),
      spec: spec,
    );
  }

  Future<bool> _showProofPhotoDialog({
    required String title,
    required String message,
    required String confirmLabel,
    required Future<void> Function(
      TailorOrderDetailController controller,
      PickedPhoto photo,
    ) onSubmit,
  }) async {
    final done = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (_) => ProofPhotoDialog(
        title: title,
        message: message,
        confirmLabel: confirmLabel,
        onSubmit: (photo) => onSubmit(
          ref.read(
            tailorOrderDetailControllerProvider(widget.orderId).notifier,
          ),
          photo,
        ),
      ),
    );
    return done == true;
  }

  Future<void> _addFabricReturnPhoto() async {
    final added = await _showProofPhotoDialog(
      title: 'Photograph the fabric',
      message:
          'Show all of the fabric as it is now, with any cut pieces. The customer will see it.',
      confirmLabel: 'Send photo',
      onSubmit: (controller, photo) => controller.addFabricReturnPhoto(photo),
    );
    if (mounted && added) _showSnack('Photo sent. Now hand it to the rider.');
  }

  Future<void> _showReasonDialog(TailorTransitionActionSpec spec) async {
    final outcome = await showDialog<_ReasonDialogOutcome>(
      context: context,
      barrierDismissible: false,
      builder: (_) => _ReasonTransitionDialog(
        orderId: widget.orderId,
        spec: spec,
      ),
    );
    if (!mounted || outcome == null) return;
    if (outcome.conflictMessage != null) {
      _showSnack(outcome.conflictMessage!);
    } else if (outcome.succeeded) {
      _onTransitionSuccess(spec);
    }
  }

  Future<void> _showCompletionDateDialog(
    OrderDetail detail,
    TailorTransitionActionSpec spec,
  ) async {
    final now = _now();
    final today = DateTime(now.year, now.month, now.day);
    final firstDate = today.add(const Duration(days: 1));
    final lastDate = today.add(const Duration(days: 365));
    final defaultDays = _resolveDefaultTurnaroundDays(detail);
    var selectedDate = today.add(Duration(days: defaultDays));
    if (selectedDate.isBefore(firstDate)) selectedDate = firstDate;
    if (selectedDate.isAfter(lastDate)) selectedDate = lastDate;

    String? fieldError;
    var submitting = false;

    await showDialog<void>(
      context: context,
      barrierDismissible: false,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDialogState) {
          return AlertDialog(
            title: Text(spec.confirmTitle),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(spec.confirmMessage),
                const SizedBox(height: 16),
                InkWell(
                  key: const Key('pick_completion_date_tile'),
                  borderRadius: BorderRadius.circular(12),
                  onTap: submitting
                      ? null
                      : () async {
                          final picked = await showDatePicker(
                            context: ctx,
                            initialDate: selectedDate,
                            firstDate: firstDate,
                            lastDate: lastDate,
                          );
                          if (picked != null) {
                            setDialogState(() {
                              selectedDate = picked;
                              fieldError = null;
                            });
                          }
                        },
                  child: InputDecorator(
                    decoration: InputDecoration(
                      labelText: 'Completion date',
                      suffixIcon: const Icon(Icons.calendar_today_outlined),
                      errorText: fieldError,
                    ),
                    child: Text(_formatDateOnly(selectedDate)),
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  'Allowed range: ${_formatDateOnly(firstDate)} to ${_formatDateOnly(lastDate)}',
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ),
            actions: [
              TextButton(
                onPressed: submitting ? null : () => Navigator.of(ctx).pop(),
                child: const Text('Cancel'),
              ),
              FilledButton(
                key: const Key('confirm_completion_date_button'),
                onPressed: submitting
                    ? null
                    : () async {
                        if (!selectedDate.isAfter(today) ||
                            selectedDate.isAfter(lastDate)) {
                          setDialogState(
                            () => fieldError =
                                'Date must be after today and within 365 days.',
                          );
                          return;
                        }
                        setDialogState(() {
                          submitting = true;
                          fieldError = null;
                        });
                        try {
                          await ref
                              .read(
                                tailorOrderDetailControllerProvider(
                                  widget.orderId,
                                ).notifier,
                              )
                              .applyTransition(
                                OrderTransitionRequest(
                                  to: OrderStatus.timelineIssued,
                                  completionDate: selectedDate,
                                ),
                              );
                          if (!ctx.mounted) return;
                          Navigator.of(ctx).pop();
                          if (mounted) {
                            _onTransitionSuccess(spec);
                          }
                        } on ValidationFailure catch (failure) {
                          if (!ctx.mounted) return;
                          setDialogState(() {
                            submitting = false;
                            fieldError =
                                failure.fieldErrors['completionDate'] ??
                                    failure.message;
                          });
                        } on ConflictFailure catch (failure) {
                          if (!ctx.mounted) return;
                          Navigator.of(ctx).pop();
                          _showSnack(failure.message);
                        } on AppFailure catch (failure) {
                          if (!ctx.mounted) return;
                          setDialogState(() {
                            submitting = false;
                            fieldError = failure.message;
                          });
                        }
                      },
                child: const Text('Save date'),
              ),
            ],
          );
        },
      ),
    );
  }

  Future<void> _executeTransition(
    OrderTransitionRequest request, {
    required TailorTransitionActionSpec spec,
  }) async {
    try {
      await ref
          .read(tailorOrderDetailControllerProvider(widget.orderId).notifier)
          .applyTransition(request);
      if (!mounted) return;
      _onTransitionSuccess(spec);
    } on ConflictFailure catch (failure) {
      if (!mounted) return;
      _showSnack(failure.message);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      _showSnack(failure.message);
    }
  }

  void _onTransitionSuccess(TailorTransitionActionSpec spec) {
    if (spec.postSuccessNotice != null) {
      setState(() => _postAcceptNotice = spec.postSuccessNotice);
      _showSnack(spec.postSuccessNotice!);
    } else {
      _showSnack('Order updated.');
    }
  }

  Future<void> _showAskMoreTimeDialog(OrderTimeline timeline) async {
    final now = _now();
    final today = DateTime(now.year, now.month, now.day);
    final current = timeline.completionDate;
    final firstDate = current != null
        ? DateTime(current.year, current.month, current.day)
            .add(const Duration(days: 1))
        : today.add(const Duration(days: 1));
    final lastDate = today.add(const Duration(days: 365));
    if (firstDate.isAfter(lastDate)) {
      _showSnack('No later date is available within 365 days.');
      return;
    }

    var selectedDate = firstDate.add(const Duration(days: 2));
    if (selectedDate.isAfter(lastDate)) selectedDate = lastDate;

    final reasonCtrl = TextEditingController();
    String? errorText;
    var submitting = false;

    try {
      await showDialog<void>(
        context: context,
        barrierDismissible: false,
        builder: (ctx) => StatefulBuilder(
          builder: (ctx, setDialogState) {
            return AlertDialog(
              title: Text(
                'Ask for more time',
                style: AppTextStyles.heading(fontSize: 20),
              ),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'You can ask once. The customer must agree.',
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.muted,
                      ),
                    ),
                    const SizedBox(height: 14),
                    InkWell(
                      key: const Key('tailor_extension_date_tile'),
                      borderRadius: BorderRadius.circular(12),
                      onTap: submitting
                          ? null
                          : () async {
                              final picked = await showDatePicker(
                                context: ctx,
                                initialDate: selectedDate,
                                firstDate: firstDate,
                                lastDate: lastDate,
                              );
                              if (picked != null) {
                                setDialogState(() {
                                  selectedDate = picked;
                                  errorText = null;
                                });
                              }
                            },
                      child: InputDecorator(
                        decoration: const InputDecoration(
                          labelText: 'New completion date',
                          suffixIcon: Icon(Icons.calendar_today_outlined),
                        ),
                        child: Text(_formatDateOnly(selectedDate)),
                      ),
                    ),
                    const SizedBox(height: 12),
                    TextField(
                      key: const Key('tailor_extension_reason_field'),
                      controller: reasonCtrl,
                      maxLines: 3,
                      maxLength: 500,
                      enabled: !submitting,
                      decoration: InputDecoration(
                        labelText: 'Reason',
                        hintText:
                            'Explain to the customer why you need more time',
                        errorText: errorText,
                      ),
                      onChanged: (_) {
                        if (errorText != null) {
                          setDialogState(() => errorText = null);
                        }
                      },
                    ),
                  ],
                ),
              ),
              actions: [
                TextButton(
                  onPressed: submitting ? null : () => Navigator.of(ctx).pop(),
                  child: const Text('Cancel'),
                ),
                FilledButton(
                  key: const Key('tailor_submit_extension_button'),
                  style: FilledButton.styleFrom(
                    backgroundColor: AppColors.oxblood,
                    foregroundColor: AppColors.champagne,
                  ),
                  onPressed: submitting
                      ? null
                      : () async {
                          final reason = reasonCtrl.text.trim();
                          if (reason.isEmpty) {
                            setDialogState(
                              () => errorText = 'Please enter a reason.',
                            );
                            return;
                          }
                          setDialogState(() {
                            submitting = true;
                            errorText = null;
                          });
                          try {
                            await ref
                                .read(
                                  tailorOrderDetailControllerProvider(
                                    widget.orderId,
                                  ).notifier,
                                )
                                .requestExtension(
                                  newCompletionDate: selectedDate,
                                  reason: reason,
                                );
                            if (!ctx.mounted) return;
                            Navigator.of(ctx).pop();
                            if (mounted) {
                              _showSnack(
                                'Request sent to the customer for approval.',
                              );
                            }
                          } on AppFailure catch (failure) {
                            if (!ctx.mounted) return;
                            setDialogState(() {
                              submitting = false;
                              errorText = failure.message;
                            });
                          }
                        },
                  child: const Text('Send request'),
                ),
              ],
            );
          },
        ),
      );
    } finally {
      reasonCtrl.dispose();
    }
  }

  Future<void> _reportItemClaim(TailorOrderDetailController controller) async {
    await showReportItemClaimSheet(
      context,
      onSubmit: (request) => controller.fileClaim(request),
    );
  }

  void _showSnack(String message) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(message)),
    );
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NotificationsState>(notificationsControllerProvider, (_, next) {
      final role = ref.read(authControllerProvider).session?.role;
      for (final item in next.items) {
        if (NotificationRouteResolver.isTrackingRefreshTitle(
          item.title,
          role,
        )) {
          if (_lastSeenTrackingNotificationId != item.id) {
            _lastSeenTrackingNotificationId = item.id;
            ref
                .read(
                  tailorOrderDetailControllerProvider(widget.orderId).notifier,
                )
                .refreshTracking();
          }
          break;
        }
      }
    });

    final state =
        ref.watch(tailorOrderDetailControllerProvider(widget.orderId));
    final controller =
        ref.read(tailorOrderDetailControllerProvider(widget.orderId).notifier);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Order detail'),
        actions: [
          PopupMenuButton<String>(
            key: const Key('tailor_order_menu_button'),
            onSelected: (value) {
              if (value == 'claim') {
                _reportItemClaim(controller);
              }
            },
            itemBuilder: (_) => const [
              PopupMenuItem<String>(
                key: Key('tailor_order_menu_report_claim'),
                value: 'claim',
                child: Text('Report lost or damaged item'),
              ),
            ],
          ),
        ],
      ),
      body: LoadingOverlay(
        isLoading: state.isSubmittingTransition,
        message: 'Updating order...',
        child: _buildBody(state, controller),
      ),
    );
  }

  Widget _buildBody(
    TailorOrderDetailState state,
    TailorOrderDetailController controller,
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

    final trimmedNote = detail.notes?.trim() ?? '';
    final isRiderDelivery = detail.deliveryMethod == DeliveryMethod.delivery;
    final reworkReason = timeline.latestReworkReason;
    final exceptions = timeline.exceptions ?? detail.exceptions;

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          _OrderHeaderCard(
            detail: detail,
            timeline: timeline,
            exceptions: exceptions,
          ),
          if (exceptions?.lateSinceUtc != null) ...[
            const SizedBox(height: 12),
            _TailorLateWarningBanner(
              dateWasSet: timeline.completionDate != null,
            ),
          ],
          if (exceptions?.fabricReturn case final fabricReturn?) ...[
            const SizedBox(height: 12),
            FabricReturnCard(
              fabricReturn: fabricReturn,
              dueLabel: _formatDateTime(fabricReturn.dueAtUtc.toLocal()),
              onAddPhoto: _addFabricReturnPhoto,
            ),
          ],
          if (exceptions != null &&
              (exceptions.canRequestExtension ||
                  exceptions.extension != null)) ...[
            const SizedBox(height: 12),
            _TailorExtensionCard(
              exceptions: exceptions,
              onAskMoreTime: () => _showAskMoreTimeDialog(timeline),
            ),
          ],
          if (timeline.status == OrderStatus.rework) ...[
            const SizedBox(height: 12),
            _TailorRemakeCard(
              remakesUsed: exceptions?.remakesUsed ?? 1,
              reason: reworkReason,
              isRiderDelivery: isRiderDelivery,
            ),
          ],
          if (_postAcceptNotice != null &&
              timeline.status == OrderStatus.accepted) ...[
            const SizedBox(height: 12),
            _InfoNoticeCard(
              icon: Icons.payments_outlined,
              text: _postAcceptNotice!,
            ),
          ],
          if (timeline.tailorHasFabric &&
              exceptions?.lateSinceUtc == null) ...[
            const SizedBox(height: 12),
            const _InfoNoticeCard(
              key: Key('fabric_with_tailor_notice'),
              icon: Icons.verified_user_outlined,
              text:
                  "This order can no longer be cancelled. You've been paid an advance; the rest comes when the customer confirms receipt.",
            ),
          ],
          if (detail.designPhotoUrls.isNotEmpty) ...[
            const SizedBox(height: 14),
            OrderDesignPhotosCard(photoUrls: detail.designPhotoUrls),
          ],
          if (trimmedNote.isNotEmpty) ...[
            const SizedBox(height: 14),
            _CustomerNoteCard(note: trimmedNote),
          ],
          if (isRiderDelivery && state.tracking != null) ...[
            const SizedBox(height: 14),
            _HandoverAndEtaSection(
              tracking: state.tracking!,
              nowUtc: _now().toUtc(),
            ),
          ],
          if (timeline.nextActions.isNotEmpty) ...[
            const SizedBox(height: 14),
            _NextActionsCard(
              currentStatus: timeline.status,
              nextActions: timeline.nextActions,
              reworkReason: reworkReason,
              onSelectAction: (target) =>
                  _handleAction(detail, timeline, target),
            ),
          ],
          for (final (kind, title) in const [
            (OrderPhotoKind.fabricReturn, 'Your photo of the fabric'),
            (OrderPhotoKind.ready, 'Your photo of the finished garment'),
          ])
            if (timeline.photos.any((p) => p.kind == kind)) ...[
              const SizedBox(height: 14),
              OrderPhotoCard(photos: timeline.photos, kind: kind, title: title),
            ],
          if (detail.designSpec != null) ...[
            const SizedBox(height: 14),
            DesignSpecCard(spec: detail.designSpec!),
          ],
          if (detail.lengths != null) ...[
            const SizedBox(height: 14),
            OrderLengthsCard(lengths: detail.lengths!, unit: _unit),
          ],
          if (detail.measurements != null) ...[
            const SizedBox(height: 14),
            _MeasurementSheetCard(
              measurements: detail.measurements!,
              unit: _unit,
              onUnitChanged: (u) => setState(() => _unit = u),
            ),
          ],
          const SizedBox(height: 14),
          _TimelineCard(
            events: timeline.events,
            deliveryMethod: detail.deliveryMethod,
          ),
          const SizedBox(height: 14),
          OutlinedButton.icon(
            key: const Key('tailor_report_claim_button'),
            style: OutlinedButton.styleFrom(
              foregroundColor: AppColors.error,
              side: const BorderSide(color: AppColors.error),
              minimumSize: const Size(double.infinity, 46),
            ),
            onPressed: () => _reportItemClaim(controller),
            icon: const Icon(Icons.report_problem_outlined, size: 18),
            label: const Text('Report lost or damaged item'),
          ),
        ],
      ),
    );
  }
}

class _OrderHeaderCard extends StatelessWidget {
  final OrderDetail detail;
  final OrderTimeline timeline;
  final OrderExceptions? exceptions;

  const _OrderHeaderCard({
    required this.detail,
    required this.timeline,
    this.exceptions,
  });

  @override
  Widget build(BuildContext context) {
    final hasMovedDate = exceptions != null &&
        exceptions!.hasMovedCompletionDate(timeline.completionDate);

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
                  CurrencyFormatter.formatNaira(detail.priceMinor),
                  style: AppTextStyles.label(
                    color: AppColors.oxblood,
                    fontSize: 16,
                  ),
                ),
              ],
            ),
            if (detail.tailorVoucher != null) ...[
              const SizedBox(height: 6),
              Text(
                'Your code ${detail.tailorVoucher!.code} took ${CurrencyFormatter.formatNaira(detail.tailorVoucher!.discountMinor)} off. It comes out of your share.',
                key: const Key('tailor_voucher_note'),
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ],
            const SizedBox(height: 10),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.3),
                borderRadius: BorderRadius.circular(20),
              ),
              child: Text(
                timeline.status.plainLabel,
                style: AppTextStyles.label(
                  color: AppColors.oxblood,
                  fontSize: 12.5,
                ),
              ),
            ),
            const SizedBox(height: 12),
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
                Text(
                  detail.deliveryMethod.label,
                  style: AppTextStyles.body(fontSize: 13.5),
                ),
              ],
            ),
            if (timeline.completionDate != null) ...[
              const SizedBox(height: 6),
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
                          ? 'Completion date: ${_formatDateOnly(timeline.completionDate!)} · Originally ${_formatDateOnly(exceptions!.originalCompletionDate!)}'
                          : 'Completion date: ${_formatDateOnly(timeline.completionDate!)}',
                      key: const Key('tailor_completion_date_text'),
                      style: AppTextStyles.body(
                        fontSize: 13.5,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ],
              ),
            ],
            if (exceptions?.remakeDueDate case final remakeDue?) ...[
              const SizedBox(height: 6),
              Text(
                'Finish the remake by ${_formatDateOnly(remakeDue)}',
                key: const Key('tailor_remake_due_text'),
                style: AppTextStyles.label(
                  fontSize: 13.5,
                  color: AppColors.oxblood,
                ),
              ),
            ],
            if (exceptions?.cancelledForLateTailor == true) ...[
              const SizedBox(height: 8),
              Text(
                'Cancelled for late tailor',
                key: const Key('tailor_cancelled_for_late_badge'),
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

class _TailorLateWarningBanner extends StatelessWidget {
  /// False when the order is late because no completion date was ever set.
  final bool dateWasSet;

  const _TailorLateWarningBanner({required this.dateWasSet});

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('tailor_late_warning_banner'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.errorSurface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.error.withValues(alpha: 0.45)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.warning_amber_rounded,
            size: 20,
            color: AppColors.error,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              dateWasSet
                  ? 'This order is late. The customer can now cancel for a full refund, and you would repay what you were paid.'
                  : 'You have not set a completion date in time. Set one now, or the customer can cancel for a full refund and you would repay what you were paid.',
              style: AppTextStyles.body(
                fontSize: 13,
                color: AppColors.ink,
                fontWeight: FontWeight.w500,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _TailorExtensionCard extends StatelessWidget {
  final OrderExceptions exceptions;
  final VoidCallback onAskMoreTime;

  const _TailorExtensionCard({
    required this.exceptions,
    required this.onAskMoreTime,
  });

  @override
  Widget build(BuildContext context) {
    final ext = exceptions.extension;
    return Card(
      key: const Key('tailor_extension_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.schedule_outlined,
                  size: 18,
                  color: AppColors.oxblood,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    'Completion date extension',
                    style: AppTextStyles.heading(fontSize: 17),
                  ),
                ),
                if (ext != null)
                  Container(
                    key: const Key('tailor_extension_used_badge'),
                    padding: const EdgeInsets.symmetric(
                      horizontal: 9,
                      vertical: 3,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.3),
                      borderRadius: BorderRadius.circular(16),
                    ),
                    child: Text(
                      'Extension used',
                      style: AppTextStyles.label(
                        fontSize: 11.5,
                        color: AppColors.oxblood,
                      ),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            if (exceptions.canRequestExtension && ext == null) ...[
              Text(
                'You can ask once. The customer must agree.',
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.muted,
                ),
              ),
              const SizedBox(height: 10),
              OutlinedButton.icon(
                key: const Key('tailor_ask_more_time_button'),
                style: OutlinedButton.styleFrom(
                  foregroundColor: AppColors.oxblood,
                  side: const BorderSide(color: AppColors.oxblood),
                  minimumSize: const Size(double.infinity, 46),
                ),
                onPressed: onAskMoreTime,
                icon: const Icon(Icons.edit_calendar_outlined, size: 18),
                label: const Text('Ask for more time'),
              ),
            ] else if (ext != null) ...[
              Text(
                'Requested move: ${_formatDateOnly(ext.previousDate)} → ${_formatDateOnly(ext.requestedDate)} (${ext.status.label})',
                key: Key('tailor_extension_status_${ext.status.apiValue}'),
                style: AppTextStyles.body(
                  fontSize: 13.5,
                  fontWeight: FontWeight.w600,
                ),
              ),
              if (ext.reason.trim().isNotEmpty) ...[
                const SizedBox(height: 4),
                Text(
                  ext.reason.trim(),
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }
}

class _TailorRemakeCard extends StatelessWidget {
  final int remakesUsed;
  final String? reason;
  final bool isRiderDelivery;

  const _TailorRemakeCard({
    required this.remakesUsed,
    this.reason,
    required this.isRiderDelivery,
  });

  @override
  Widget build(BuildContext context) {
    final displayUsed = remakesUsed > 0 ? remakesUsed : 1;
    return Container(
      key: const Key('tailor_remake_card'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.25),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.6)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(
                Icons.build_outlined,
                size: 18,
                color: AppColors.oxblood,
              ),
              const SizedBox(width: 8),
              Text(
                'Remake $displayUsed of 2',
                style: AppTextStyles.label(
                  fontSize: 14,
                  color: AppColors.oxblood,
                ),
              ),
            ],
          ),
          if (reason != null && reason!.trim().isNotEmpty) ...[
            const SizedBox(height: 6),
            Text(
              reason!.trim(),
              style: AppTextStyles.body(fontSize: 13.5, color: AppColors.ink),
            ),
          ],
          if (isRiderDelivery) ...[
            const SizedBox(height: 6),
            Text(
              'A rider is bringing the garment back. Confirm the drop-off with your code to start sewing.',
              key: const Key('tailor_remake_rider_note'),
              style: AppTextStyles.body(
                fontSize: 12.5,
                color: AppColors.muted,
              ),
            ),
          ],
          const SizedBox(height: 6),
          Text(
            'Once you have the garment back, you have 7 days to finish the remake. After that the order counts as late.',
            key: const Key('tailor_remake_deadline_note'),
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
          ),
        ],
      ),
    );
  }
}

class _InfoNoticeCard extends StatelessWidget {
  final IconData icon;
  final String text;

  const _InfoNoticeCard({
    super.key,
    required this.icon,
    required this.text,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.22),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.5)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, size: 20, color: AppColors.oxblood),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              text,
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
          ),
        ],
      ),
    );
  }
}

class _CustomerNoteCard extends StatelessWidget {
  final String note;

  const _CustomerNoteCard({required this.note});

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('customer_note_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Note from the customer',
              style: AppTextStyles.heading(fontSize: 17),
            ),
            const SizedBox(height: 8),
            // Plain text only: never render markdown or clickable links.
            Text(
              note,
              style: AppTextStyles.body(fontSize: 14),
            ),
          ],
        ),
      ),
    );
  }
}

class _HandoverAndEtaSection extends StatelessWidget {
  final OrderTracking tracking;
  final DateTime nowUtc;

  const _HandoverAndEtaSection({
    required this.tracking,
    required this.nowUtc,
  });

  @override
  Widget build(BuildContext context) {
    final visibleTrips = tracking.trips
        .where((t) => t.shouldShowHandoverCode || (t.isActive && t.eta != null))
        .toList();
    if (visibleTrips.isEmpty) return const SizedBox.shrink();

    return Column(
      children: [
        for (final trip in visibleTrips) ...[
          if (trip.shouldShowHandoverCode) ...[
            Container(
              key: Key('handover_code_card_${trip.tripId}'),
              width: double.infinity,
              padding: const EdgeInsets.all(18),
              decoration: BoxDecoration(
                color: AppColors.oxblood,
                borderRadius: BorderRadius.circular(16),
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    trip.returningToTailor
                        ? (trip.kind == TripKind.fabricReturn
                            ? 'Fabric coming back to your workshop'
                            : 'Garment coming back to your workshop')
                        : trip.kind.label,
                    style: AppTextStyles.label(
                      color: AppColors.champagne,
                      fontSize: 12,
                    ),
                  ),
                  const SizedBox(height: 6),
                  Text(
                    'Your handover code: ${trip.handoverCode}',
                    style: AppTextStyles.heading(
                      color: AppColors.ivory,
                      fontSize: 22,
                    ),
                  ),
                  const SizedBox(height: 6),
                  Text(
                    'Read it to the rider in person only. Never send it by message.',
                    style: AppTextStyles.body(
                      color: AppColors.ivory.withValues(alpha: 0.9),
                      fontSize: 13,
                    ),
                  ),
                  if (trip.isActive && trip.eta != null) ...[
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        const Icon(
                          Icons.schedule_outlined,
                          size: 16,
                          color: AppColors.champagne,
                        ),
                        const SizedBox(width: 6),
                        Text(
                          trip.eta!.arrivalLabel(nowUtc: nowUtc),
                          style: AppTextStyles.label(
                            color: AppColors.champagne,
                            fontSize: 13,
                          ),
                        ),
                      ],
                    ),
                  ],
                ],
              ),
            ),
            const SizedBox(height: 10),
          ] else if (trip.isActive && trip.eta != null) ...[
            Card(
              margin: EdgeInsets.zero,
              child: ListTile(
                leading: const Icon(
                  Icons.two_wheeler_outlined,
                  color: AppColors.oxblood,
                ),
                title: Text(
                  trip.eta!.arrivalLabel(nowUtc: nowUtc),
                  style: AppTextStyles.label(fontSize: 14),
                ),
                subtitle: Text(trip.kind.label),
              ),
            ),
            const SizedBox(height: 10),
          ],
        ],
      ],
    );
  }
}

class _NextActionsCard extends StatelessWidget {
  final OrderStatus currentStatus;
  final List<OrderStatus> nextActions;
  final String? reworkReason;
  final ValueChanged<OrderStatus> onSelectAction;

  const _NextActionsCard({
    required this.currentStatus,
    required this.nextActions,
    required this.reworkReason,
    required this.onSelectAction,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text('Next step', style: AppTextStyles.heading(fontSize: 18)),
            const SizedBox(height: 12),
            if (currentStatus == OrderStatus.rework &&
                reworkReason != null &&
                reworkReason!.isNotEmpty) ...[
              Container(
                padding: const EdgeInsets.all(12),
                margin: const EdgeInsets.only(bottom: 12),
                decoration: BoxDecoration(
                  color: AppColors.champagne.withValues(alpha: 0.25),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Requested changes',
                      style: AppTextStyles.label(
                        color: AppColors.oxblood,
                        fontSize: 12,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(reworkReason!,
                        style: AppTextStyles.body(fontSize: 13)),
                  ],
                ),
              ),
            ],
            for (final target in nextActions) ...[
              _buildActionButton(target),
              const SizedBox(height: 8),
            ],
          ],
        ),
      ),
    );
  }

  Widget _buildActionButton(OrderStatus target) {
    final spec = TailorTransitionActionSpec.forMove(
      currentStatus: currentStatus,
      target: target,
    );
    if (spec.isDestructive) {
      return OutlinedButton(
        key: Key('order_action_${target.apiValue}'),
        style: OutlinedButton.styleFrom(
          foregroundColor: AppColors.error,
          side: const BorderSide(color: AppColors.error),
          padding: const EdgeInsets.symmetric(vertical: 14),
        ),
        onPressed: () => onSelectAction(target),
        child: Text(spec.buttonLabel),
      );
    }
    return FilledButton(
      key: Key('order_action_${target.apiValue}'),
      style: FilledButton.styleFrom(
        backgroundColor: AppColors.oxblood,
        foregroundColor: AppColors.ivory,
        padding: const EdgeInsets.symmetric(vertical: 14),
      ),
      onPressed: () => onSelectAction(target),
      child: Text(spec.buttonLabel),
    );
  }
}

class _MeasurementSheetCard extends StatelessWidget {
  final OrderMeasurements measurements;
  final MeasurementUnit unit;
  final ValueChanged<MeasurementUnit> onUnitChanged;

  const _MeasurementSheetCard({
    required this.measurements,
    required this.unit,
    required this.onUnitChanged,
  });

  @override
  Widget build(BuildContext context) {
    final fitNotes = measurements.notes?.trim() ?? '';

    return Card(
      key: const Key('measurement_sheet_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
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
                        'Measurement sheet',
                        style: AppTextStyles.heading(fontSize: 18),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        measurements.recipientLabel != null
                            ? 'For: ${measurements.recipientLabel} · Version ${measurements.number}'
                            : 'Version ${measurements.number}',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.muted,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        'Gender: ${measurements.gender?.label ?? 'not given yet'}',
                        key: const Key('measurement_gender_text'),
                        style: AppTextStyles.label(
                          fontSize: 13.5,
                          color: AppColors.oxblood,
                        ),
                      ),
                    ],
                  ),
                ),
                MeasurementUnitToggle(unit: unit, onChanged: onUnitChanged),
              ],
            ),
            if (measurements.isEstimate) ...[
              const SizedBox(height: 12),
              const EstimateBadge(),
              const SizedBox(height: 6),
              Text(
                'From a body scan estimate. Check key measurements at fitting. '
                'Top length is nape to crotch and outseam is waist to floor, '
                'not the finished garment length.',
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.oxblood,
                ),
              ),
            ],
            if (measurements.unusual.isNotEmpty) ...[
              const SizedBox(height: 12),
              UnusualMeasurementsNotice(
                unusual: measurements.unusual,
                unit: unit,
                advice: 'Check these with the customer before you cut.',
              ),
            ],
            const SizedBox(height: 14),
            for (final group in MeasurementGroup.values) ...[
              Padding(
                padding: const EdgeInsets.only(top: 8, bottom: 6),
                child: Text(
                  group.label,
                  style: AppTextStyles.label(
                    color: AppColors.gold,
                    fontSize: 12.5,
                  ),
                ),
              ),
              for (final spec
                  in MeasurementFieldSpec.all.where((f) => f.group == group))
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 5),
                  child: Row(
                    mainAxisAlignment: MainAxisAlignment.spaceBetween,
                    children: [
                      Text(spec.label, style: AppTextStyles.body(fontSize: 14)),
                      Text(
                        _formatValue(measurements.values.valueFor(spec.key)),
                        style: AppTextStyles.label(
                          fontSize: 14,
                          color: AppColors.ink,
                        ),
                      ),
                    ],
                  ),
                ),
            ],
            if (fitNotes.isNotEmpty) ...[
              const Divider(height: 24),
              Text('Fit notes', style: AppTextStyles.label(fontSize: 13.5)),
              const SizedBox(height: 4),
              Text(fitNotes, style: AppTextStyles.body(fontSize: 13.5)),
            ],
          ],
        ),
      ),
    );
  }

  String _formatValue(double? cm) {
    if (cm == null) return '—';
    return unit.formatFromCm(cm);
  }
}

class _TimelineCard extends StatelessWidget {
  final List<OrderEvent> events;
  final DeliveryMethod deliveryMethod;

  const _TimelineCard({required this.events, required this.deliveryMethod});

  String _statusLabel(OrderStatus status) =>
      status == OrderStatus.delivered &&
              deliveryMethod == DeliveryMethod.selfPickup
          ? 'Collected'
          : status.plainLabel;

  @override
  Widget build(BuildContext context) {
    final newestFirst = events.reversed.toList();

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Timeline', style: AppTextStyles.heading(fontSize: 18)),
            const SizedBox(height: 12),
            if (newestFirst.isEmpty)
              Text(
                'No events recorded yet.',
                style: AppTextStyles.body(color: AppColors.muted),
              )
            else
              for (final event in newestFirst) ...[
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Container(
                        width: 10,
                        height: 10,
                        margin: const EdgeInsets.only(top: 5, right: 12),
                        decoration: const BoxDecoration(
                          color: AppColors.oxblood,
                          shape: BoxShape.circle,
                        ),
                      ),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              _statusLabel(event.toStatus),
                              style: AppTextStyles.label(fontSize: 14),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              '${event.actorLabel(event.actor.displayLabel)} • ${_formatDateTime(event.occurredAtUtc.toLocal())}',
                              style: AppTextStyles.body(
                                fontSize: 12,
                                color: AppColors.muted,
                              ),
                            ),
                            if (event.reason != null &&
                                event.reason!.trim().isNotEmpty) ...[
                              const SizedBox(height: 4),
                              Text(
                                event.reason!.trim(),
                                style: AppTextStyles.body(fontSize: 13),
                              ),
                            ],
                          ],
                        ),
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

String _formatDateTime(DateTime date) {
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${_formatDateOnly(date)}, $hh:$mm';
}

class _ReasonDialogOutcome {
  final bool succeeded;
  final String? conflictMessage;

  const _ReasonDialogOutcome({
    this.succeeded = false,
    this.conflictMessage,
  });
}

class _ReasonTransitionDialog extends ConsumerStatefulWidget {
  final String orderId;
  final TailorTransitionActionSpec spec;

  const _ReasonTransitionDialog({
    required this.orderId,
    required this.spec,
  });

  @override
  ConsumerState<_ReasonTransitionDialog> createState() =>
      _ReasonTransitionDialogState();
}

class _ReasonTransitionDialogState
    extends ConsumerState<_ReasonTransitionDialog> {
  final _reasonCtrl = TextEditingController();
  String? _selectedQuickPick;
  String? _fieldError;
  bool _submitting = false;

  @override
  void dispose() {
    _reasonCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final reason = _reasonCtrl.text.trim();
    if (reason.isEmpty) {
      setState(() => _fieldError = 'Please provide a reason.');
      return;
    }
    if (reason.length > 500) {
      setState(() => _fieldError = 'Reason must be 500 characters or fewer.');
      return;
    }
    setState(() {
      _submitting = true;
      _fieldError = null;
    });
    try {
      await ref
          .read(tailorOrderDetailControllerProvider(widget.orderId).notifier)
          .applyTransition(
            OrderTransitionRequest(
              to: widget.spec.target,
              reason: reason,
            ),
          );
      if (!mounted) return;
      Navigator.of(context).pop(const _ReasonDialogOutcome(succeeded: true));
    } on ValidationFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _fieldError = failure.fieldErrors['reason'] ?? failure.message;
      });
    } on ConflictFailure catch (failure) {
      if (!mounted) return;
      Navigator.of(context)
          .pop(_ReasonDialogOutcome(conflictMessage: failure.message));
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _fieldError = failure.message;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final spec = widget.spec;
    return AlertDialog(
      title: Text(spec.confirmTitle),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(spec.confirmMessage),
            if (spec.quickReasons.isNotEmpty) ...[
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: spec.quickReasons.map((pick) {
                  final selected = _selectedQuickPick == pick;
                  return ChoiceChip(
                    label: Text(pick),
                    selected: selected,
                    onSelected: _submitting
                        ? null
                        : (_) {
                            setState(() {
                              _selectedQuickPick = pick;
                              _fieldError = null;
                              if (pick != 'Other') {
                                _reasonCtrl.text = pick;
                              } else if (spec.quickReasons
                                  .contains(_reasonCtrl.text.trim())) {
                                _reasonCtrl.clear();
                              }
                            });
                          },
                  );
                }).toList(),
              ),
            ],
            const SizedBox(height: 12),
            TextField(
              key: const Key('transition_reason_field'),
              controller: _reasonCtrl,
              maxLines: 3,
              maxLength: 500,
              enabled: !_submitting,
              decoration: InputDecoration(
                labelText: 'Reason',
                hintText: 'Explain clearly (up to 500 characters)',
                errorText: _fieldError,
              ),
              onChanged: (_) {
                if (_fieldError != null) {
                  setState(() => _fieldError = null);
                }
              },
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('submit_reason_transition_button'),
          onPressed: _submitting ? null : _submit,
          child: Text(spec.buttonLabel),
        ),
      ],
    );
  }
}
