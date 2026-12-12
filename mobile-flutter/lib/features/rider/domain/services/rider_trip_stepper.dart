import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../entities/rider_entities.dart';

enum RiderTripStepState {
  completed,
  current,
  upcoming,
}

class RiderTripStep {
  final String label;
  final RiderTripStepState state;

  const RiderTripStep({
    required this.label,
    required this.state,
  });
}

/// Builds the 4-step trip progress bar (`Accepted`, `At pickup`, `In transit`,
/// `Delivered`) strictly from server-provided fields (`nextHandover`,
/// `pickedUpAtUtc`, `droppedOffAtUtc`, and `status`), never from local guesses.
List<RiderTripStep> buildRiderTripSteps(RiderTrip trip) {
  const labels = ['Accepted', 'At pickup', 'In transit', 'Delivered'];

  if (trip.status == RiderTripStatus.completed ||
      trip.droppedOffAtUtc != null) {
    return [
      for (final label in labels)
        RiderTripStep(label: label, state: RiderTripStepState.completed),
    ];
  }

  final int currentIndex;
  if (trip.pickedUpAtUtc != null ||
      trip.nextHandover == HandoverStage.dropoff) {
    currentIndex = 2; // In transit (heading to drop-off)
  } else if (trip.nextHandover == HandoverStage.pickup) {
    currentIndex = 1; // At pickup
  } else {
    currentIndex = 0; // Accepted
  }

  return [
    for (var i = 0; i < labels.length; i++)
      RiderTripStep(
        label: labels[i],
        state: i < currentIndex
            ? RiderTripStepState.completed
            : i == currentIndex
                ? RiderTripStepState.current
                : RiderTripStepState.upcoming,
      ),
  ];
}

/// Local garment-bag / handover checklist items (never sent to server).
List<String> handoverChecklistItems({
  required TripKind kind,
  required HandoverStage stage,
}) {
  if (stage == HandoverStage.dropoff) {
    return const ['Handed to the right person'];
  }
  return switch (kind) {
    TripKind.materialPickup => const ['Fabric counted and bagged'],
    TripKind.delivery => const [
        'Garment bag sealed',
        'No visible damage',
      ],
  };
}

/// Lowercase role name of the person reading out the 4-digit code at [stage].
String handoverPartyRoleName({
  required TripKind kind,
  required HandoverStage stage,
}) {
  return switch ((kind, stage)) {
    (TripKind.materialPickup, HandoverStage.pickup) => 'customer',
    (TripKind.materialPickup, HandoverStage.dropoff) => 'tailor',
    (TripKind.delivery, HandoverStage.pickup) => 'tailor',
    (TripKind.delivery, HandoverStage.dropoff) => 'customer',
  };
}

/// Drop-off confirmation explanation matching T22 section 5.
String? handoverStageExplanation({
  required TripKind kind,
  required HandoverStage stage,
}) {
  if (stage != HandoverStage.dropoff) return null;
  return kind == TripKind.materialPickup
      ? 'This confirms the tailor has the fabric.'
      : 'This marks the order delivered.';
}
