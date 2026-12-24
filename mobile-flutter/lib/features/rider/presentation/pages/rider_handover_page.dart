import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/services/camera_photo_picker.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/services/rider_trip_stepper.dart';
import '../state/rider_profile_provider.dart';
import '../state/rider_trips_provider.dart';

/// Handover confirmation screen for both `pickup` and `dropoff` stages
/// (`/rider/trips/:tripId/handover/:stage`).
///
/// Never logs or persists the 4-digit handover code. Preserves entered code and
/// uploaded `photoKey` across transient network failures so the rider can retry.
class RiderHandoverPage extends ConsumerStatefulWidget {
  final String tripId;
  final HandoverStage stage;
  final RiderTrip? initialTrip;

  const RiderHandoverPage({
    super.key,
    required this.tripId,
    required this.stage,
    this.initialTrip,
  });

  @override
  ConsumerState<RiderHandoverPage> createState() => _RiderHandoverPageState();
}

class _RiderHandoverPageState extends ConsumerState<RiderHandoverPage> {
  final TextEditingController _codeController = TextEditingController();
  final Set<int> _checkedItems = <int>{};

  String? _uploadedPhotoKey;
  bool _uploadingPhoto = false;
  bool _submitting = false;
  String? _photoNote;
  String? _errorMessage;
  bool _lockedByWrongCodes = false;
  DateTime? _lockedUntilUtc;
  Timer? _lockCountdownTimer;
  DateTime _nowUtc = DateTime.now().toUtc();

  @override
  void initState() {
    super.initState();
    final seeded = widget.initialTrip;
    if (seeded != null) {
      if (seeded.handoverLockedUntilUtc != null) {
        _setLockUntil(seeded.handoverLockedUntilUtc!);
      }
      Future.microtask(() {
        if (!mounted) return;
        ref
            .read(riderTripDetailControllerProvider(widget.tripId).notifier)
            .applyUpdatedTrip(seeded);
      });
    }
  }

  @override
  void dispose() {
    _lockCountdownTimer?.cancel();
    _codeController.dispose();
    super.dispose();
  }

  void _setLockUntil(DateTime untilUtc) {
    final normalized = untilUtc.toUtc();
    _lockedUntilUtc = normalized;
    _nowUtc = DateTime.now().toUtc();
    _lockCountdownTimer?.cancel();
    if (normalized.isAfter(_nowUtc)) {
      _lockCountdownTimer = Timer.periodic(const Duration(seconds: 1), (_) {
        if (!mounted) return;
        final now = DateTime.now().toUtc();
        setState(() => _nowUtc = now);
        if (!normalized.isAfter(now)) {
          _lockCountdownTimer?.cancel();
          _lockCountdownTimer = null;
        }
      });
    }
  }

  int get _lockSecondsRemaining {
    final until = _lockedUntilUtc;
    if (until == null) return 0;
    final diff = until.difference(_nowUtc).inSeconds;
    return diff > 0 ? diff : 0;
  }

  bool get _isLocked => _lockSecondsRemaining > 0;

  Future<void> _captureOptionalPhoto() async {
    if (_uploadingPhoto) return;
    final picker = ref.read(cameraPhotoPickerProvider);
    final picked = await picker();
    if (picked == null || !mounted) return;

    setState(() {
      _uploadingPhoto = true;
      _photoNote = null;
    });
    try {
      final key = await ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .uploadHandoverPhoto(
            stage: widget.stage,
            bytes: picked.bytes,
            contentType: picked.contentType,
          );
      if (!mounted) return;
      setState(() {
        _uploadedPhotoKey = key;
        _photoNote = 'Photo attached.';
      });
    } on ServerFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _photoNote = failure.statusCode == 503
            ? 'Photo storage is unavailable right now. You can carry on without a photo.'
            : failure.message;
      });
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _photoNote = failure.message;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _photoNote =
            'Could not upload photo right now. You can carry on without one.';
      });
    } finally {
      if (mounted) {
        setState(() => _uploadingPhoto = false);
      }
    }
  }

  Future<void> _submit(RiderTrip trip) async {
    if (_submitting) return;
    final needsPin = trip.nextHandoverNeedsPin ?? true;
    final code = _codeController.text.trim();
    if (needsPin && !RegExp(r'^[0-9]{4}$').hasMatch(code)) {
      setState(() => _errorMessage = 'Enter the 4-digit code to continue.');
      return;
    }

    setState(() {
      _submitting = true;
      _errorMessage = null;
    });

    try {
      final coords =
          await ref.read(riderLocationServiceProvider).getCurrentCoordinates();
      if (!mounted) return;

      final updated = await ref
          .read(riderTripDetailControllerProvider(widget.tripId).notifier)
          .confirmHandover(
            stage: widget.stage,
            input: ConfirmHandoverInput(
              code: needsPin ? code : null,
              photoKey: _uploadedPhotoKey,
              latitude: coords?.latitude,
              longitude: coords?.longitude,
            ),
          );
      if (!mounted) return;
      Navigator.of(context).pop(updated);
    } on ValidationFailure catch (failure) {
      if (!mounted) return;
      // Wrong code: clear input and display server message (including tries left).
      _codeController.clear();
      setState(() => _errorMessage = failure.message);
    } on HandoverLockedFailure catch (failure) {
      if (!mounted) return;
      _codeController.clear();
      final until = failure.handoverLockedUntilUtc ??
          DateTime.now().toUtc().add(const Duration(minutes: 15));
      setState(() {
        _lockedByWrongCodes = true;
        _errorMessage = failure.message;
        _setLockUntil(until);
      });
    } on ConflictFailure catch (failure) {
      if (!mounted) return;
      setState(() => _errorMessage = failure.message);
    } on NetworkFailure catch (failure) {
      if (!mounted) return;
      // Keep entered code and uploaded photoKey intact so rider can retry once back online.
      setState(() => _errorMessage = failure.message);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() => _errorMessage = failure.message);
    } catch (_) {
      if (!mounted) return;
      setState(
        () => _errorMessage = 'Could not confirm handover. Please try again.',
      );
    } finally {
      if (mounted) {
        setState(() => _submitting = false);
      }
    }
  }

  String _formatCountdown(int totalSeconds) {
    final minutes = totalSeconds ~/ 60;
    final seconds = totalSeconds % 60;
    return '${minutes.toString().padLeft(2, '0')}:${seconds.toString().padLeft(2, '0')}';
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(riderTripDetailControllerProvider(widget.tripId));
    final controller =
        ref.read(riderTripDetailControllerProvider(widget.tripId).notifier);
    final trip = state.trip;

    if (trip != null &&
        trip.handoverLockedUntilUtc != null &&
        _lockedUntilUtc == null) {
      _setLockUntil(trip.handoverLockedUntilUtc!);
    }

    return Scaffold(
      appBar: AppBar(
        title: Text(
          switch (widget.stage) {
            HandoverStage.transfer => 'Take over the goods',
            HandoverStage.pickup => 'Record pickup',
            HandoverStage.dropoff => 'Record drop-off',
          },
        ),
      ),
      body: LoadingOverlay(
        isLoading: _submitting || state.isSubmitting || _uploadingPhoto,
        message: _uploadingPhoto
            ? 'Uploading handover photo...'
            : 'Confirming handover...',
        child: _buildBody(state, controller, trip),
      ),
    );
  }

  Widget _buildBody(
    RiderTripDetailState state,
    RiderTripDetailController controller,
    RiderTrip? trip,
  ) {
    if (state.error != null && trip == null) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && trip == null) {
      return const RingTLoadingView(message: 'Loading handover...');
    }
    if (trip == null) {
      return const EmptyStateView(
        icon: Icons.pin_outlined,
        title: 'Trip unavailable',
        message: 'We could not load this trip right now.',
      );
    }

    final checklist = handoverChecklistItems(
      kind: trip.kind,
      stage: widget.stage,
    );
    final allChecked = _checkedItems.length >= checklist.length;
    final partyRole = handoverPartyRoleName(
      kind: trip.kind,
      stage: widget.stage,
      stopParty: trip.stopForStage(widget.stage)?.party,
    );
    final dropoffExplanation = handoverStageExplanation(
      kind: trip.kind,
      stage: widget.stage,
      returningToTailor: trip.isReturningToTailor,
    );
    final needsPin = trip.nextHandoverNeedsPin ?? true;
    final isFabricReturnPickup = trip.kind == TripKind.fabricReturn &&
        widget.stage == HandoverStage.pickup;
    final canSubmit =
        allChecked && !_isLocked && !_submitting && !state.isSubmitting;

    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
      children: [
        Card(
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Pre-handover checks',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 6),
                for (var i = 0; i < checklist.length; i++)
                  CheckboxListTile(
                    key: Key('handover_check_$i'),
                    contentPadding: EdgeInsets.zero,
                    controlAffinity: ListTileControlAffinity.leading,
                    activeColor: AppColors.oxblood,
                    value: _checkedItems.contains(i),
                    title: Text(
                      checklist[i],
                      style: AppTextStyles.body(fontSize: 14),
                    ),
                    onChanged: (checked) {
                      setState(() {
                        if (checked == true) {
                          _checkedItems.add(i);
                        } else {
                          _checkedItems.remove(i);
                        }
                      });
                    },
                  ),
                Text(
                  "Can't tick an item? Go back and tap Report an issue.",
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ),
          ),
        ),
        const SizedBox(height: 14),
        Card(
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  isFabricReturnPickup
                      ? 'Photo of the fabric'
                      : 'Photo of goods (optional)',
                  style: AppTextStyles.heading(fontSize: 17),
                ),
                const SizedBox(height: 4),
                Text(
                  isFabricReturnPickup
                      ? 'Show the fabric as it is now, with any cut pieces. You need this photo if the tailor has not added one.'
                      : 'Take a quick photo of the sealed bag or fabric. This is optional and never blocks handover.',
                  key: const Key('handover_photo_hint'),
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
                const SizedBox(height: 10),
                OutlinedButton.icon(
                  key: const Key('handover_take_photo_button'),
                  onPressed: _uploadingPhoto ? null : _captureOptionalPhoto,
                  icon: Icon(
                    _uploadedPhotoKey != null
                        ? Icons.check_circle_outline
                        : Icons.camera_alt_outlined,
                    size: 18,
                  ),
                  label: Text(
                    _uploadedPhotoKey != null ? 'Retake photo' : 'Take photo',
                  ),
                ),
                if (_photoNote != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    _photoNote!,
                    key: const Key('handover_photo_note'),
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: _uploadedPhotoKey != null
                          ? AppColors.success
                          : AppColors.muted,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ),
        const SizedBox(height: 14),
        Card(
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Handover code',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 8),
                if (!needsPin)
                  Container(
                    key: const Key('handover_no_code_banner'),
                    width: double.infinity,
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.25),
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(
                        color: AppColors.gold.withValues(alpha: 0.45),
                      ),
                    ),
                    child: Text(
                      'No code needed for this customer.',
                      style: AppTextStyles.body(
                        fontSize: 14,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  )
                else ...[
                  Text(
                    'Ask the $partyRole for their 4-digit code. They read it from their app.',
                    style: AppTextStyles.body(
                      fontSize: 13.5,
                      color: AppColors.ink,
                    ),
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    key: const Key('handover_code_field'),
                    controller: _codeController,
                    enabled: !_isLocked && !state.isSubmitting,
                    keyboardType: TextInputType.number,
                    maxLength: 4,
                    inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                    decoration: const InputDecoration(
                      labelText: '4-digit handover code',
                      hintText: '0000',
                    ),
                  ),
                ],
                if (dropoffExplanation != null) ...[
                  const SizedBox(height: 10),
                  Text(
                    dropoffExplanation,
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.muted,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ),
        if (_isLocked) ...[
          const SizedBox(height: 12),
          Container(
            key: const Key('handover_locked_banner'),
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: AppColors.errorSurface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(
                color: AppColors.error.withValues(alpha: 0.45),
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Handovers paused for ${_formatCountdown(_lockSecondsRemaining)}',
                  style: AppTextStyles.label(
                    fontSize: 14,
                    color: AppColors.error,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  _lockedByWrongCodes
                      ? "We've sent a new code to the $partyRole."
                      : "Too many wrong attempts. We've sent a new code to the $partyRole.",
                  style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
                ),
              ],
            ),
          ),
        ],
        if (_errorMessage != null) ...[
          const SizedBox(height: 12),
          Container(
            key: const Key('handover_error_banner'),
            padding: const EdgeInsets.all(12),
            decoration: BoxDecoration(
              color: AppColors.errorSurface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(
                color: AppColors.error.withValues(alpha: 0.45),
              ),
            ),
            child: Text(
              _errorMessage!,
              style: AppTextStyles.body(fontSize: 13, color: AppColors.error),
            ),
          ),
        ],
        const SizedBox(height: 16),
        TailorFitPrimaryButton(
          key: const Key('confirm_handover_submit_button'),
          label: switch (widget.stage) {
            HandoverStage.transfer => 'I have the goods',
            HandoverStage.pickup => 'Confirm pickup',
            HandoverStage.dropoff => 'Confirm drop-off',
          },
          isLoading: state.isSubmitting,
          onPressed: canSubmit ? () => _submit(trip) : null,
        ),
      ],
    );
  }
}
