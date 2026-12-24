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
  if (trip.nextHandover == HandoverStage.transfer) {
    currentIndex = 1; // Collecting the goods from the rider who has them
  } else if (trip.pickedUpAtUtc != null ||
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
  if (stage == HandoverStage.transfer) {
    return const ['You have everything the other rider had', 'No visible damage'];
  }
  if (stage == HandoverStage.dropoff) {
    return const ['Handed to the right person'];
  }
  return switch (kind) {
    TripKind.materialPickup || TripKind.fabricReturn => const [
        'Fabric counted and bagged',
      ],
    TripKind.delivery || TripKind.returnTrip => const [
        'Garment bag sealed',
        'No visible damage',
      ],
    TripKind.unknown => const ['Package sealed and verified'],
  };
}

/// Lowercase role name of the person reading out the 4-digit code at [stage].
/// When [stopParty] is available from `RiderTrip.stops`, it is authoritative
/// (including missed deliveries returning to the tailor).
String handoverPartyRoleName({
  required TripKind kind,
  required HandoverStage stage,
  HandoverParty? stopParty,
}) {
  if (stopParty != null && stopParty != HandoverParty.rider) {
    return stopParty.label.toLowerCase();
  }
  return switch ((kind, stage)) {
    (_, HandoverStage.transfer) => 'other rider',
    (TripKind.materialPickup, HandoverStage.pickup) => 'customer',
    (TripKind.materialPickup, HandoverStage.dropoff) => 'tailor',
    (TripKind.returnTrip, HandoverStage.pickup) => 'customer',
    (TripKind.returnTrip, HandoverStage.dropoff) => 'tailor',
    (TripKind.delivery, HandoverStage.pickup) => 'tailor',
    (TripKind.delivery, HandoverStage.dropoff) => 'customer',
    (TripKind.fabricReturn, HandoverStage.pickup) => 'tailor',
    (TripKind.fabricReturn, HandoverStage.dropoff) => 'customer',
    (TripKind.unknown, _) => 'recipient',
  };
}

/// Drop-off confirmation explanation matching T22 section 5 and T29.
String? handoverStageExplanation({
  required TripKind kind,
  required HandoverStage stage,
  bool returningToTailor = false,
}) {
  if (stage == HandoverStage.transfer) {
    return 'Once you confirm, you are responsible for the goods, not the other rider.';
  }
  if (stage != HandoverStage.dropoff) return null;
  if (returningToTailor) {
    return 'This confirms the item is back safely at the tailor workshop.';
  }
  return switch (kind) {
    TripKind.materialPickup => 'This confirms the tailor has the fabric.',
    TripKind.returnTrip =>
      'This confirms the tailor received the garment for remake.',
    TripKind.fabricReturn =>
      'This confirms the customer received their fabric back.',
    TripKind.delivery => 'This marks the order delivered.',
    TripKind.unknown => 'This completes the drop-off.',
  };
}
