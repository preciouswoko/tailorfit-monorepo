import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/services/rider_trip_stepper.dart';
import '../state/rider_profile_provider.dart';
import '../state/rider_trips_provider.dart';

/// Single rider trip screen (`/rider/trips/:tripId`).
/// Loads `GET /api/riders/me/trips/{tripId}`, displays server-driven steps,
/// active pickup/drop-off stops with Call & Navigate (without caching stops to
/// disk), carrying-goods liability reminder, handover launch, and Report an issue.
class RiderTripDetailPage extends ConsumerStatefulWidget {
  final String tripId;
  final RiderTrip? initialTrip;

  const RiderTripDetailPage({
    super.key,
    required this.tripId,
    this.initialTrip,
  });

  @override
  ConsumerState<RiderTripDetailPage> createState() =>
      _RiderTripDetailPageState();
}

class _RiderTripDetailPageState extends ConsumerState<RiderTripDetailPage> {
  static const List<String> _issueQuickPicks = [
    "Can't reach the customer",
    "Can't find the address",
    'Item damaged',
    'Other',
  ];

  @override
  void initState() {
    super.initState();
    final seeded = widget.initialTrip;
    if (seeded != null) {
      Future.microtask(() {
        if (!mounted) return;
        ref
            .read(riderTripDetailControllerProvider(widget.tripId).notifier)
            .applyUpdatedTrip(seeded);
      });
    }
  }

  Future<void> _callStop(RiderTripStop stop) async {
    final phone = stop.phoneNumber?.trim();
    if (phone == null || phone.isEmpty) return;
    try {
      await ref.read(riderExternalLauncherProvider).callPhone(phone);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _navigateToStop(RiderTripStop stop) async {
    try {
      await ref.read(riderExternalLauncherProvider).navigateTo(
            latitude: stop.latitude,
            longitude: stop.longitude,
            label: stop.name,
          );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _openHandover(RiderTrip trip, HandoverStage stage) async {
    final updated = await context.push<RiderTrip>(
      '/rider/trips/${trip.tripId}/handover/${stage.urlSegment}',
      extra: trip,
    );
    if (!mounted) return;
    if (updated != null) {
      ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .applyUpdatedTrip(updated);
    } else {
      await ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .load(silent: true);
    }
    if (!mounted) return;
    await ref
        .read(riderTripsListControllerProvider.notifier)
        .refresh(silent: true);
  }

  Future<void> _reportIssue() async {
    final result = await showDialog<({String subject, String description})>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _ReportIssueDialog(quickPicks: _issueQuickPicks),
    );
    if (result == null || !mounted) return;
    try {
      await ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .reportIssue(
            subject: result.subject,
            description: result.description,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Issue reported. Support will follow up shortly.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _raiseOrderDispute() async {
    final reason = await showDialog<String>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _RiderDisputeDialog(),
    );
    if (reason == null || !mounted) return;
    try {
      await ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .raiseOrderDispute(reason: reason);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Order dispute raised. Support has paused the order for review.',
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
    final state = ref.watch(riderTripDetailControllerProvider(widget.tripId));
    final controller =
        ref.read(riderTripDetailControllerProvider(widget.tripId).notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('Trip details')),
      body: LoadingOverlay(
        isLoading: state.isSubmitting,
        message: 'Submitting...',
        child: _buildBody(state, controller),
      ),
    );
  }

  Widget _buildBody(
    RiderTripDetailState state,
    RiderTripDetailController controller,
  ) {
    if (state.error != null && state.trip == null) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && state.trip == null) {
      return const RingTLoadingView(message: 'Loading trip...');
    }

    final trip = state.trip;
    if (trip == null) {
      return const EmptyStateView(
        icon: Icons.local_shipping_outlined,
        title: 'Trip unavailable',
        message: 'We could not load this trip right now.',
      );
    }

    final steps = buildRiderTripSteps(trip);
    final km = (trip.distanceMeters / 1000).toStringAsFixed(1);
    final stops = trip.isAssigned
        ? (trip.stops ?? const <RiderTripStop>[])
        : const <RiderTripStop>[];

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          Container(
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
                    Text(
                      '${trip.riderKindLabel} • ${trip.status.label}',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.champagne,
                      ),
                    ),
                    const Spacer(),
                    Text(
                      CurrencyFormatter.formatNaira(trip.riderPayMinor),
                      style: AppTextStyles.heading(
                        fontSize: 20,
                        color: AppColors.champagne,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 6),
                Text(
                  '${trip.fromArea} → ${trip.toArea}',
                  style: AppTextStyles.heading(
                    fontSize: 20,
                    color: AppColors.ivory,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  '$km km • Your pay',
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.ivory.withValues(alpha: 0.85),
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 14),
          _RiderTripStepBar(steps: steps),
          if (trip.isCarryingGoods) ...[
            const SizedBox(height: 12),
            Container(
              key: const Key('rider_carrying_goods_banner'),
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.25),
                borderRadius: BorderRadius.circular(12),
                border: Border.all(
                  color: AppColors.gold.withValues(alpha: 0.5),
                ),
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(
                    Icons.shield_outlined,
                    size: 18,
                    color: AppColors.oxblood,
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      "You're responsible for this item until it's handed over (Fabric Care and Liability Agreement).",
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.ink,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
          if (stops.isNotEmpty) ...[
            const SizedBox(height: 14),
            for (final stop in stops) ...[
              _RiderTripStopCard(
                stop: stop,
                isCurrentStop: trip.nextHandover == stop.stage,
                isDone: (stop.stage == HandoverStage.pickup &&
                        trip.pickedUpAtUtc != null) ||
                    (stop.stage == HandoverStage.dropoff &&
                        trip.droppedOffAtUtc != null),
                onCall: stop.hasPhoneNumber ? () => _callStop(stop) : null,
                onNavigate: () => _navigateToStop(stop),
                onRecordHandover: trip.nextHandover == stop.stage
                    ? () => _openHandover(trip, stop.stage)
                    : null,
              ),
              const SizedBox(height: 12),
            ],
          ] else if (!trip.isAssigned) ...[
            const SizedBox(height: 14),
            Card(
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Text(
                  trip.status == RiderTripStatus.completed
                      ? 'This trip is completed. Stop addresses are no longer shown for customer privacy.'
                      : 'This trip is no longer active.',
                  style: AppTextStyles.body(
                    fontSize: 13.5,
                    color: AppColors.muted,
                  ),
                ),
              ),
            ),
          ],
          const SizedBox(height: 12),
          OutlinedButton.icon(
            key: const Key('rider_report_issue_button'),
            style: OutlinedButton.styleFrom(
              foregroundColor: AppColors.error,
              side: const BorderSide(color: AppColors.error),
              minimumSize: const Size(double.infinity, 48),
            ),
            onPressed: _reportIssue,
            icon: const Icon(Icons.flag_outlined, size: 18),
            label: const Text('Report an issue'),
          ),
          if (trip.isAssigned) ...[
            const SizedBox(height: 10),
            OutlinedButton.icon(
              key: const Key('rider_raise_dispute_button'),
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.oxblood,
                side: const BorderSide(color: AppColors.oxblood),
                minimumSize: const Size(double.infinity, 48),
              ),
              onPressed: _raiseOrderDispute,
              icon: const Icon(Icons.gavel_outlined, size: 18),
              label: const Text('Raise order dispute'),
            ),
          ],
        ],
      ),
    );
  }
}

class _RiderTripStepBar extends StatelessWidget {
  final List<RiderTripStep> steps;

  const _RiderTripStepBar({required this.steps});

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('rider_trip_step_bar'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: [
            for (var i = 0; i < steps.length; i++) ...[
              Expanded(
                child: _StepPill(step: steps[i]),
              ),
              if (i != steps.length - 1) const SizedBox(width: 6),
            ],
          ],
        ),
      ),
    );
  }
}

class _StepPill extends StatelessWidget {
  final RiderTripStep step;

  const _StepPill({required this.step});

  @override
  Widget build(BuildContext context) {
    final (bg, fg, border) = switch (step.state) {
      RiderTripStepState.completed => (
          AppColors.oxblood,
          AppColors.ivory,
          AppColors.oxblood,
        ),
      RiderTripStepState.current => (
          AppColors.champagne.withValues(alpha: 0.45),
          AppColors.oxblood,
          AppColors.oxblood,
        ),
      RiderTripStepState.upcoming => (
          AppColors.ivory,
          AppColors.muted,
          AppColors.border,
        ),
    };

    return Container(
      key: Key('rider_step_${step.label}_${step.state.name}'),
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 8),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: border),
      ),
      child: Text(
        step.label,
        textAlign: TextAlign.center,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
        style: AppTextStyles.label(fontSize: 11.5, color: fg),
      ),
    );
  }
}

class _RiderTripStopCard extends StatelessWidget {
  final RiderTripStop stop;
  final bool isCurrentStop;
  final bool isDone;
  final VoidCallback? onCall;
  final VoidCallback onNavigate;
  final VoidCallback? onRecordHandover;

  const _RiderTripStopCard({
    required this.stop,
    required this.isCurrentStop,
    required this.isDone,
    required this.onCall,
    required this.onNavigate,
    required this.onRecordHandover,
  });

  @override
  Widget build(BuildContext context) {
    final directions = stop.directions?.trim() ?? '';
    return Card(
      key: Key('rider_stop_card_${stop.stage.urlSegment}'),
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(
          color: isCurrentStop ? AppColors.oxblood : AppColors.border,
          width: isCurrentStop ? 1.8 : 1,
        ),
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 9,
                    vertical: 3,
                  ),
                  decoration: BoxDecoration(
                    color: isDone
                        ? AppColors.success.withValues(alpha: 0.14)
                        : AppColors.champagne.withValues(alpha: 0.35),
                    borderRadius: BorderRadius.circular(16),
                  ),
                  child: Text(
                    '${stop.stage.label} • ${stop.party.label}',
                    style: AppTextStyles.label(
                      fontSize: 12,
                      color: isDone ? AppColors.success : AppColors.oxblood,
                    ),
                  ),
                ),
                if (isDone) ...[
                  const Spacer(),
                  const Icon(
                    Icons.check_circle_outline,
                    size: 18,
                    color: AppColors.success,
                  ),
                ],
              ],
            ),
            const SizedBox(height: 10),
            Text(
              stop.name,
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 4),
            Text(
              stop.formattedLocation,
              style: AppTextStyles.body(fontSize: 14, color: AppColors.ink),
            ),
            if (directions.isNotEmpty) ...[
              const SizedBox(height: 6),
              Text(
                'Directions: $directions',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ],
            const SizedBox(height: 12),
            Row(
              children: [
                if (onCall != null) ...[
                  Expanded(
                    child: OutlinedButton.icon(
                      key: Key('rider_stop_call_${stop.stage.urlSegment}'),
                      onPressed: onCall,
                      icon: const Icon(Icons.phone_outlined, size: 18),
                      label: const Text('Call'),
                    ),
                  ),
                  const SizedBox(width: 8),
                ],
                Expanded(
                  child: OutlinedButton.icon(
                    key: Key('rider_stop_navigate_${stop.stage.urlSegment}'),
                    onPressed: onNavigate,
                    icon: const Icon(Icons.navigation_outlined, size: 18),
                    label: const Text('Navigate'),
                  ),
                ),
              ],
            ),
            if (onRecordHandover != null) ...[
              const SizedBox(height: 12),
              TailorFitPrimaryButton(
                key: Key('rider_record_handover_${stop.stage.urlSegment}'),
                label: stop.stage == HandoverStage.pickup
                    ? 'Record pickup'
                    : 'Record drop-off',
                onPressed: onRecordHandover,
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _ReportIssueDialog extends StatefulWidget {
  final List<String> quickPicks;

  const _ReportIssueDialog({required this.quickPicks});

  @override
  State<_ReportIssueDialog> createState() => _ReportIssueDialogState();
}

class _ReportIssueDialogState extends State<_ReportIssueDialog> {
  final TextEditingController _detailsCtrl = TextEditingController();
  late String _selectedSubject;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _selectedSubject = widget.quickPicks.first;
  }

  @override
  void dispose() {
    _detailsCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Report an issue'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Wrap(
              spacing: 6,
              runSpacing: 6,
              children: [
                for (final pick in widget.quickPicks)
                  ChoiceChip(
                    key: Key('issue_pick_$pick'),
                    selected: _selectedSubject == pick,
                    onSelected: (_) => setState(() => _selectedSubject = pick),
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    label: Text(
                      pick,
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: _selectedSubject == pick
                            ? AppColors.ivory
                            : AppColors.ink,
                      ),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 12),
            TextField(
              key: const Key('rider_issue_description_field'),
              controller: _detailsCtrl,
              maxLines: 3,
              maxLength: 2000,
              decoration: InputDecoration(
                labelText: 'Details',
                hintText: 'Explain what happened so support can help',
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
          key: const Key('confirm_rider_issue_button'),
          style: FilledButton.styleFrom(
            backgroundColor: AppColors.oxblood,
            foregroundColor: AppColors.champagne,
          ),
          onPressed: () {
            final details = _detailsCtrl.text.trim();
            if (details.isEmpty) {
              setState(() => _errorText = 'Please enter details.');
              return;
            }
            Navigator.of(context).pop((
              subject: _selectedSubject,
              description: details,
            ));
          },
          child: const Text('Send report'),
        ),
      ],
    );
  }
}

class _RiderDisputeDialog extends StatefulWidget {
  const _RiderDisputeDialog();

  @override
  State<_RiderDisputeDialog> createState() => _RiderDisputeDialogState();
}

class _RiderDisputeDialogState extends State<_RiderDisputeDialog> {
  final _reasonCtrl = TextEditingController();
  String? _errorText;

  @override
  void dispose() {
    _reasonCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Raise order dispute'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'This pauses the order and alerts TailorFit Support to review the handover or item issue.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            TextField(
              key: const Key('rider_dispute_reason_field'),
              controller: _reasonCtrl,
              maxLines: 3,
              maxLength: 500,
              decoration: InputDecoration(
                labelText: 'Dispute reason',
                hintText: 'Describe what went wrong at pickup or drop-off',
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
          key: const Key('confirm_rider_dispute_button'),
          style: FilledButton.styleFrom(
            backgroundColor: AppColors.error,
            foregroundColor: AppColors.ivory,
          ),
          onPressed: () {
            final reason = _reasonCtrl.text.trim();
            if (reason.isEmpty) {
              setState(() => _errorText = 'Please enter a reason.');
              return;
            }
            Navigator.of(context).pop(reason);
          },
          child: const Text('Raise dispute'),
        ),
      ],
    );
  }
}
