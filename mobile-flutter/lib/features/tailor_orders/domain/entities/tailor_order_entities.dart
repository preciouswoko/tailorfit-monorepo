import '../../../design_ideas/domain/entities/design_idea_entities.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../../../shared/entities/gender.dart';

/// Order list group filter matching `OrderGroup` in `contracts/openapi.yaml`.
enum OrderGroup {
  inProgress('InProgress'),
  completed('Completed'),
  cancelled('Cancelled');

  final String apiValue;
  const OrderGroup(this.apiValue);

  static OrderGroup fromApi(String? raw) {
    for (final value in values) {
      if (value.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return value;
      }
    }
    return OrderGroup.inProgress;
  }
}

/// Segments shown in the Tailor Orders tab.
enum TailorOrderSegment {
  newOrders('new', 'New'),
  inProgress('in_progress', 'In progress'),
  completed('completed', 'Completed'),
  cancelled('cancelled', 'Cancelled');

  final String queryValue;
  final String label;
  const TailorOrderSegment(this.queryValue, this.label);

  static TailorOrderSegment? fromQuery(String? raw) {
    if (raw == null) return null;
    final normalized = raw.trim().toLowerCase();
    for (final segment in values) {
      if (segment.queryValue == normalized) return segment;
    }
    return null;
  }
}

/// Order lifecycle status matching `OrderStatus` in `contracts/openapi.yaml`.
enum OrderStatus {
  placed('Placed', 'New, waiting for you'),
  accepted('Accepted', 'Waiting for payment'),
  paid('Paid', 'Paid'),
  materialPickup('MaterialPickup', 'Rider collecting the fabric'),
  materialReceived('MaterialReceived', 'Fabric with you'),
  timelineIssued('TimelineIssued', 'Date set'),
  cutting('Cutting', 'Cutting'),
  sewing('Sewing', 'Sewing'),
  fittingQc('FittingQC', 'Fitting and QC'),
  readyForPickup('ReadyForPickup', 'Ready'),
  outForDelivery('OutForDelivery', 'With the rider'),
  delivered('Delivered', 'Delivered'),
  completed('Completed', 'Completed'),
  cancelled('Cancelled', 'Cancelled'),
  disputed('Disputed', 'On hold'),
  rework('Rework', 'Changes requested');

  final String apiValue;
  final String plainLabel;
  const OrderStatus(this.apiValue, this.plainLabel);

  static OrderStatus? tryFromApi(String? raw) {
    if (raw == null) return null;
    final normalized = raw.trim().toLowerCase();
    for (final status in values) {
      if (status.apiValue.toLowerCase() == normalized) return status;
    }
    return null;
  }

  static OrderStatus fromApi(String? raw) =>
      tryFromApi(raw) ?? OrderStatus.placed;

  /// True once the fabric is with the tailor and the order can no longer be cancelled.
  bool get isPostFabricReceived => switch (this) {
        OrderStatus.materialReceived ||
        OrderStatus.timelineIssued ||
        OrderStatus.cutting ||
        OrderStatus.sewing ||
        OrderStatus.fittingQc ||
        OrderStatus.readyForPickup ||
        OrderStatus.outForDelivery ||
        OrderStatus.delivered ||
        OrderStatus.completed ||
        OrderStatus.rework =>
          true,
        _ => false,
      };
}

/// Actor who triggered an `OrderEvent`.
enum OrderActor {
  customer('Customer', 'Customer'),
  tailor('Tailor', 'You'),
  rider('Rider', 'Rider'),
  admin('Admin', 'TailorFit Support'),
  system('System', 'System');

  final String apiValue;
  final String displayLabel;
  const OrderActor(this.apiValue, this.displayLabel);

  static OrderActor fromApi(String? raw) {
    for (final actor in values) {
      if (actor.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return actor;
      }
    }
    return OrderActor.system;
  }
}

/// Delivery mode matching `DeliveryMethod` in `contracts/openapi.yaml`.
enum DeliveryMethod {
  delivery('Delivery', 'Rider delivery'),
  selfPickup('SelfPickup', 'Customer collects from you');

  final String apiValue;
  final String label;
  const DeliveryMethod(this.apiValue, this.label);

  static DeliveryMethod fromApi(String? raw) {
    for (final m in values) {
      if (m.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return m;
    }
    return DeliveryMethod.delivery;
  }
}

class OrderSummary {
  final String orderId;
  final String? designId;
  final String title;
  final OrderStatus status;
  final OrderGroup group;
  final int priceMinor;
  final String currency;
  final DateTime? completionDate;
  final DateTime placedAtUtc;
  final DateTime updatedAtUtc;

  const OrderSummary({
    required this.orderId,
    this.designId,
    required this.title,
    required this.status,
    required this.group,
    required this.priceMinor,
    required this.currency,
    this.completionDate,
    required this.placedAtUtc,
    required this.updatedAtUtc,
  });
}

class OrderPage {
  final List<OrderSummary> items;
  final int page;
  final int pageSize;
  final int total;

  const OrderPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class OrderEvent {
  final int sequence;
  final OrderStatus? fromStatus;
  final OrderStatus toStatus;
  final OrderActor actor;
  final String? reason;
  final DateTime occurredAtUtc;

  /// The rider's first name when a rider's handover moved the order.
  final String? actorName;

  const OrderEvent({
    required this.sequence,
    this.fromStatus,
    required this.toStatus,
    required this.actor,
    this.reason,
    required this.occurredAtUtc,
    this.actorName,
  });

  /// [label] for who did this, with the rider's name when known.
  String actorLabel(String label) {
    final name = actorName?.trim() ?? '';
    return name.isEmpty ? label : '$label · $name';
  }
}

/// What a tailor's proof photo shows, matching `OrderPhotoKind` in
/// `contracts/openapi.yaml`.
enum OrderPhotoKind {
  ready('Ready'),
  fabricReturn('FabricReturn');

  final String apiValue;
  const OrderPhotoKind(this.apiValue);

  static OrderPhotoKind? tryFromApi(String? raw) {
    for (final value in values) {
      if (value.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return value;
      }
    }
    return null;
  }
}

/// A photo the tailor took as proof. [url] is null once it was deleted.
class OrderPhoto {
  final OrderPhotoKind kind;
  final DateTime takenAtUtc;
  final String? url;

  const OrderPhoto({required this.kind, required this.takenAtUtc, this.url});
}

/// The customer's fabric going home after a cancellation.
class FabricReturn {
  final DateTime dueAtUtc;
  final bool photoNeeded;
  final DateTime? collectedAtUtc;
  final DateTime? closedAtUtc;

  /// True while the tailor's payouts wait for the fabric. Tailor only.
  final bool payoutsPaused;

  const FabricReturn({
    required this.dueAtUtc,
    required this.photoNeeded,
    this.collectedAtUtc,
    this.closedAtUtc,
    this.payoutsPaused = false,
  });

  bool get isWaiting => collectedAtUtc == null && closedAtUtc == null;
}

/// Frozen measurement snapshot attached to an order. Kept in memory only (NDPA).
class OrderMeasurements {
  final String versionId;
  final String setId;
  final String? setName;
  final MeasurementRelationship? relationship;
  final Gender? gender;
  final int number;
  final bool isEstimate;
  final MeasurementValues values;
  final String? notes;

  /// Values outside what people usually measure, to check with the customer.
  final List<UnusualMeasurement> unusual;

  const OrderMeasurements({
    required this.versionId,
    required this.setId,
    this.setName,
    this.relationship,
    this.gender,
    required this.number,
    required this.isEstimate,
    required this.values,
    this.notes,
    this.unusual = const [],
  });

  String? get recipientLabel {
    final trimmed = setName?.trim();
    if ((trimmed == null || trimmed.isEmpty) && relationship == null) {
      return null;
    }
    if (trimmed != null && trimmed.isNotEmpty && relationship != null) {
      return '$trimmed (${relationship!.label})';
    }
    return trimmed ?? relationship!.label;
  }
}

/// Status of a tailor's one-time completion date extension request (T29).
enum ExtensionStatus {
  pending('Pending', 'Pending'),
  accepted('Accepted', 'Accepted'),
  rejected('Rejected', 'Rejected'),
  lapsed('Lapsed', 'Lapsed');

  final String apiValue;
  final String label;
  const ExtensionStatus(this.apiValue, this.label);

  static ExtensionStatus fromApi(String? raw) {
    final normalized = (raw ?? '').trim().toLowerCase();
    for (final value in values) {
      if (value.apiValue.toLowerCase() == normalized) return value;
    }
    return ExtensionStatus.pending;
  }
}

/// The tailor's one request to move the completion date matching
/// `CompletionExtension` in `contracts/openapi.yaml`.
class CompletionExtension {
  final DateTime previousDate;
  final DateTime requestedDate;
  final String reason;
  final DateTime requestedAtUtc;
  final ExtensionStatus status;
  final DateTime? answeredAtUtc;

  const CompletionExtension({
    required this.previousDate,
    required this.requestedDate,
    required this.reason,
    required this.requestedAtUtc,
    required this.status,
    this.answeredAtUtc,
  });
}

/// Exception state on an order matching `OrderExceptions` in
/// `contracts/openapi.yaml` (deadlines, extension request, lateness, remakes).
class OrderExceptions {
  final DateTime? originalCompletionDate;
  final CompletionExtension? extension;
  final bool canRequestExtension;
  final DateTime? lateSinceUtc;
  final int remakesUsed;
  final int remakesLeft;
  final DateTime? remakeAllowedUntilUtc;
  final bool cancelledForLateTailor;

  /// When the current remake must be ready; null until the garment is back.
  final DateTime? remakeDueDate;

  /// The garment was marked ready only after the order was late.
  final bool finishedLate;
  final FabricReturn? fabricReturn;

  const OrderExceptions({
    this.originalCompletionDate,
    this.extension,
    this.canRequestExtension = false,
    this.lateSinceUtc,
    this.remakesUsed = 0,
    this.remakesLeft = 2,
    this.remakeAllowedUntilUtc,
    this.cancelledForLateTailor = false,
    this.remakeDueDate,
    this.finishedLate = false,
    this.fabricReturn,
  });

  /// True when [originalCompletionDate] is set and falls on a different
  /// calendar day from [currentCompletionDate].
  bool hasMovedCompletionDate(DateTime? currentCompletionDate) {
    final orig = originalCompletionDate;
    if (orig == null || currentCompletionDate == null) return false;
    return orig.year != currentCompletionDate.year ||
        orig.month != currentCompletionDate.month ||
        orig.day != currentCompletionDate.day;
  }

  /// True when the customer can still request a remake within the 3-day window.
  bool canRequestRemakeAt(DateTime nowUtc) {
    if (remakesLeft <= 0) return false;
    final until = remakeAllowedUntilUtc;
    if (until == null) return true;
    return nowUtc.toUtc().isBefore(until.toUtc());
  }
}

/// Item type for `POST /api/orders/{orderId}/claims`.
enum OrderClaimItem {
  fabric('Fabric', 'Fabric'),
  garment('Garment', 'Garment');

  final String apiValue;
  final String label;
  const OrderClaimItem(this.apiValue, this.label);
}

/// Problem type for `POST /api/orders/{orderId}/claims`.
enum OrderClaimProblem {
  lost('Lost', 'Lost'),
  damaged('Damaged', 'Damaged');

  final String apiValue;
  final String label;
  const OrderClaimProblem(this.apiValue, this.label);
}

/// Request body for `POST /api/orders/{orderId}/claims`.
class OrderClaimRequest {
  final OrderClaimItem item;
  final OrderClaimProblem problem;
  final String description;

  const OrderClaimRequest({
    required this.item,
    required this.problem,
    required this.description,
  });

  Map<String, dynamic> toJson() => <String, dynamic>{
        'item': item.apiValue,
        'problem': problem.apiValue,
        'description': description.trim(),
      };
}

/// Response body (`201`) from `POST /api/orders/{orderId}/claims`.
class OrderClaimResult {
  final String ticketId;
  final String orderId;
  final OrderStatus orderStatus;

  const OrderClaimResult({
    required this.ticketId,
    required this.orderId,
    required this.orderStatus,
  });
}

/// Collecting a garment in person. Present only while a self-pickup order is
/// ready to collect.
class OrderCollection {
  /// The customer's own setting; false means the tailor needs no code.
  final bool codeRequired;

  /// What the customer reads out. The server sends it to the customer only.
  final String? code;

  const OrderCollection({required this.codeRequired, this.code});
}

class OrderTimeline {
  final String orderId;
  final String title;
  final OrderStatus status;
  final int priceMinor;
  final String currency;
  final bool requiresMaterialPickup;
  final DateTime? completionDate;
  final List<OrderStatus> nextActions;
  final List<OrderEvent> events;
  final OrderExceptions? exceptions;
  final OrderCollection? collection;
  final List<OrderPhoto> photos;

  const OrderTimeline({
    required this.orderId,
    required this.title,
    required this.status,
    required this.priceMinor,
    required this.currency,
    required this.requiresMaterialPickup,
    this.completionDate,
    required this.nextActions,
    required this.events,
    this.exceptions,
    this.collection,
    this.photos = const [],
  });

  /// True once the fabric is with the tailor (including disputes raised afterward).
  bool get tailorHasFabric {
    if (status.isPostFabricReceived) return true;
    if (status == OrderStatus.disputed) {
      return events.any((e) => e.toStatus.isPostFabricReceived);
    }
    return false;
  }

  /// Most recent reason recorded for Rework, when the order is in Rework.
  String? get latestReworkReason {
    if (status != OrderStatus.rework) return null;
    for (final event in events.reversed) {
      if (event.toStatus == OrderStatus.rework &&
          event.reason != null &&
          event.reason!.trim().isNotEmpty) {
        return event.reason!.trim();
      }
    }
    return null;
  }
}

/// The tailor's own discount code, used on this order.
class OrderTailorVoucher {
  final String code;
  final int discountMinor;

  const OrderTailorVoucher({required this.code, required this.discountMinor});
}

/// Where on the body a hem ends, picked as a style.
enum HemLevel {
  waist('Waist', 'Waist'),
  hip('Hip', 'Hip'),
  midThigh('MidThigh', 'Mid-thigh'),
  knee('Knee', 'Knee'),
  calf('Calf', 'Calf'),
  ankle('Ankle', 'Ankle'),
  floor('Floor', 'Floor');

  static const List<HemLevel> forTrousers = [knee, calf, ankle, floor];

  final String apiValue;
  final String label;

  const HemLevel(this.apiValue, this.label);

  static HemLevel? tryFromApi(Object? raw) {
    for (final hem in values) {
      if (hem.apiValue == raw) return hem;
    }
    return null;
  }
}

/// The lengths the customer picked. Centimetres are set only when the order's
/// measurements came from a scan.
class OrderLengths {
  final HemLevel? topHem;
  final double? topLengthCm;
  final HemLevel? trouserHem;
  final double? trouserLengthCm;

  const OrderLengths({
    this.topHem,
    this.topLengthCm,
    this.trouserHem,
    this.trouserLengthCm,
  });
}

/// Tailor-visible order detail. Never includes customer addresses or charges.
class OrderDetail {
  final String orderId;
  final String? designId;
  final String tailorId;
  final String title;
  final OrderStatus status;
  final OrderGroup group;
  final int priceMinor;
  final String currency;
  final bool requiresMaterialPickup;
  final DeliveryMethod deliveryMethod;
  final DateTime? completionDate;
  final DateTime placedAtUtc;
  final String? notes;
  final OrderMeasurements? measurements;

  /// The design chosen in design ideas (T38), when the order has one.
  final DesignSpec? designSpec;
  final List<OrderStatus> nextActions;
  final List<OrderEvent> events;
  final OrderExceptions? exceptions;

  /// Photos of what the customer picked, cover first.
  final List<String> designPhotoUrls;

  /// The garment lengths the customer picked, or null for "as in the design".
  final OrderLengths? lengths;

  /// Set only when the customer used this tailor's own code.
  final OrderTailorVoucher? tailorVoucher;

  const OrderDetail({
    required this.orderId,
    this.designId,
    required this.tailorId,
    required this.title,
    required this.status,
    required this.group,
    required this.priceMinor,
    required this.currency,
    required this.requiresMaterialPickup,
    required this.deliveryMethod,
    this.completionDate,
    required this.placedAtUtc,
    this.notes,
    this.measurements,
    this.designSpec,
    required this.nextActions,
    required this.events,
    this.exceptions,
    this.designPhotoUrls = const [],
    this.lengths,
    this.tailorVoucher,
  });

  OrderDetail withTimeline(OrderTimeline timeline) {
    return OrderDetail(
      orderId: orderId,
      designId: designId,
      tailorId: tailorId,
      title: timeline.title.isNotEmpty ? timeline.title : title,
      status: timeline.status,
      group: group,
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      deliveryMethod: deliveryMethod,
      completionDate: timeline.completionDate,
      placedAtUtc: placedAtUtc,
      notes: notes,
      measurements: measurements,
      designSpec: designSpec,
      nextActions: timeline.nextActions,
      events: timeline.events,
      exceptions: timeline.exceptions ?? exceptions,
      designPhotoUrls: designPhotoUrls,
      lengths: lengths,
      tailorVoucher: tailorVoucher,
    );
  }
}

class OrderTransitionRequest {
  final OrderStatus to;
  final String? reason;
  final DateTime? completionDate;
  final String? collectionCode;

  /// The uploaded photo of the finished garment, when marking it ready.
  final String? photoKey;

  const OrderTransitionRequest({
    required this.to,
    this.reason,
    this.completionDate,
    this.collectionCode,
    this.photoKey,
  });

  Map<String, dynamic> toJson() {
    final map = <String, dynamic>{'to': to.apiValue};
    if (reason != null && reason!.trim().isNotEmpty) {
      map['reason'] = reason!.trim();
    }
    if (completionDate != null) {
      final y = completionDate!.year.toString().padLeft(4, '0');
      final m = completionDate!.month.toString().padLeft(2, '0');
      final d = completionDate!.day.toString().padLeft(2, '0');
      map['completionDate'] = '$y-$m-$d';
    }
    if (collectionCode != null) {
      map['collectionCode'] = collectionCode;
    }
    if (photoKey != null) {
      map['photoKey'] = photoKey;
    }
    return map;
  }
}

enum TripKind {
  materialPickup('MaterialPickup', 'Fabric collection'),
  delivery('Delivery', 'Garment pickup'),
  returnTrip('Return', 'Remake collection'),
  fabricReturn('FabricReturn', 'Fabric return'),
  unknown('Unknown', 'Delivery trip');

  final String apiValue;
  final String label;
  const TripKind(this.apiValue, this.label);

  static TripKind fromApi(String? raw) {
    final normalized = (raw ?? '').trim().toLowerCase();
    for (final k in values) {
      if (k != TripKind.unknown && k.apiValue.toLowerCase() == normalized) {
        return k;
      }
    }
    return TripKind.unknown;
  }

  /// True for trips where the rider collects from the customer and drops off
  /// at the tailor's workshop (`MaterialPickup` and `Return`).
  bool get goesFromCustomerToTailor =>
      this == TripKind.materialPickup || this == TripKind.returnTrip;
}

enum TripStage {
  awaitingCustomer('AwaitingCustomer'),
  findingRider('FindingRider'),
  headingToPickup('HeadingToPickup'),
  headingToDropoff('HeadingToDropoff'),
  handedOver('HandedOver'),
  completed('Completed'),
  cancelled('Cancelled');

  final String apiValue;
  const TripStage(this.apiValue);

  static TripStage fromApi(String? raw) {
    final normalized = (raw ?? '').trim().toLowerCase();
    for (final s in values) {
      if (s.apiValue.toLowerCase() == normalized) return s;
    }
    return TripStage.findingRider;
  }
}

class TripEta {
  final String toward;
  final int distanceMeters;
  final int durationSeconds;
  final DateTime arrivesAtUtc;
  final String source;

  const TripEta({
    required this.toward,
    required this.distanceMeters,
    required this.durationSeconds,
    required this.arrivesAtUtc,
    required this.source,
  });

  /// Human-readable arrival string ("Rider arrives in about 6 min").
  String arrivalLabel({DateTime? nowUtc}) {
    final now = (nowUtc ?? DateTime.now().toUtc()).toUtc();
    final diffSeconds = arrivesAtUtc.toUtc().difference(now).inSeconds;
    final effectiveSeconds = diffSeconds > 0 ? diffSeconds : durationSeconds;
    final minutes = (effectiveSeconds / 60).ceil().clamp(1, 999);
    return 'Rider arrives in about $minutes min';
  }
}

class RiderLocation {
  final double latitude;
  final double longitude;
  final DateTime recordedAtUtc;
  final int ageSeconds;
  final bool isStale;

  const RiderLocation({
    required this.latitude,
    required this.longitude,
    required this.recordedAtUtc,
    required this.ageSeconds,
    required this.isStale,
  });
}

class TripHandover {
  final String stage;
  final DateTime recordedAtUtc;
  final String? photoUrl;

  const TripHandover({
    required this.stage,
    required this.recordedAtUtc,
    this.photoUrl,
  });
}

class TripTracking {
  final String tripId;
  final TripKind kind;
  final String status;
  final TripStage stage;
  final String? riderVehicleType;
  final String? handoverCode;
  final RiderLocation? riderLocation;
  final TripEta? eta;
  final DateTime? pickedUpAtUtc;
  final DateTime? completedAtUtc;
  final List<TripHandover> handovers;
  final bool awaitingCustomer;
  final DateTime? searchStartsAtUtc;
  final DateTime? customerUnavailableAtUtc;
  final bool returningToTailor;

  const TripTracking({
    required this.tripId,
    required this.kind,
    required this.status,
    required this.stage,
    this.riderVehicleType,
    this.handoverCode,
    this.riderLocation,
    this.eta,
    this.pickedUpAtUtc,
    this.completedAtUtc,
    required this.handovers,
    this.awaitingCustomer = false,
    this.searchStartsAtUtc,
    this.customerUnavailableAtUtc,
    this.returningToTailor = false,
  });

  bool get _hasPickedUp =>
      pickedUpAtUtc != null || stage == TripStage.headingToDropoff;

  /// Tailor-side handover code visibility:
  /// - `MaterialPickup`: tailor receives fabric at **drop-off** (shown while active).
  /// - `Delivery`: tailor hands garment to rider at **pickup** (hidden once
  ///   picked up), UNLESS `returningToTailor` is true (missed delivery coming
  ///   back to the workshop, where the tailor holds the **drop-off** code).
  /// - `Return` (remake collection): tailor receives the garment at **drop-off**
  ///   (shown while active).
  /// - `FabricReturn` (fabric return): tailor hands fabric to rider at
  ///   **pickup** (hidden once picked up), UNLESS `returningToTailor` is true
  ///   (coming back to the workshop, where the tailor holds the **drop-off** code).
  bool get shouldShowHandoverCode {
    if (handoverCode == null || handoverCode!.trim().isEmpty) return false;
    if (!isActive || stage == TripStage.awaitingCustomer) return false;
    return switch (kind) {
      TripKind.materialPickup || TripKind.returnTrip => true,
      TripKind.delivery ||
      TripKind.fabricReturn =>
        returningToTailor || !_hasPickedUp,
      TripKind.unknown => true,
    };
  }

  /// Customer-side handover code visibility:
  /// - `MaterialPickup`: customer hands fabric to rider at **pickup** (hidden
  ///   once picked up).
  /// - `Delivery`: customer receives garment at **drop-off** (hidden when
  ///   `returningToTailor` is true or once finished).
  /// - `Return` (remake collection): customer hands garment to rider at
  ///   **pickup** (hidden once picked up).
  /// - `FabricReturn` (fabric return): customer receives fabric at **drop-off**
  ///   (hidden when `returningToTailor` is true or once finished).
  bool get shouldShowCustomerHandoverCode {
    if (handoverCode == null || handoverCode!.trim().isEmpty) return false;
    if (!isActive || stage == TripStage.awaitingCustomer) return false;
    return switch (kind) {
      TripKind.materialPickup || TripKind.returnTrip => !_hasPickedUp,
      TripKind.delivery || TripKind.fabricReturn => !returningToTailor,
      TripKind.unknown => true,
    };
  }

  bool get isAwaitingCustomer =>
      awaitingCustomer || stage == TripStage.awaitingCustomer;

  bool get isActive =>
      stage != TripStage.handedOver &&
      stage != TripStage.completed &&
      stage != TripStage.cancelled;

  TripTracking copyWith({
    TripStage? stage,
    RiderLocation? riderLocation,
    TripEta? eta,
    bool replaceEta = false,
  }) {
    return TripTracking(
      tripId: tripId,
      kind: kind,
      status: status,
      stage: stage ?? this.stage,
      riderVehicleType: riderVehicleType,
      handoverCode: handoverCode,
      riderLocation: riderLocation ?? this.riderLocation,
      eta: replaceEta ? eta : (eta ?? this.eta),
      pickedUpAtUtc: pickedUpAtUtc,
      completedAtUtc: completedAtUtc,
      handovers: handovers,
      awaitingCustomer: awaitingCustomer,
      searchStartsAtUtc: searchStartsAtUtc,
      customerUnavailableAtUtc: customerUnavailableAtUtc,
      returningToTailor: returningToTailor,
    );
  }
}

class OrderTracking {
  final String orderId;
  final String orderStatus;
  final List<TripTracking> trips;
  final bool customerPinRequired;

  const OrderTracking({
    required this.orderId,
    required this.orderStatus,
    required this.trips,
    this.customerPinRequired = true,
  });

  bool get hasActiveTrip => trips.any((t) => t.isActive);

  OrderTracking applyLocationEvent(TripLocationEvent event) {
    if (event.orderId != orderId) return this;
    var changed = false;
    final updatedTrips = trips.map((trip) {
      if (trip.tripId != event.tripId) return trip;
      changed = true;
      final updatedLocation = event.latitude != null && event.longitude != null
          ? RiderLocation(
              latitude: event.latitude!,
              longitude: event.longitude!,
              recordedAtUtc: event.recordedAtUtc,
              ageSeconds: 0,
              isStale: false,
            )
          : trip.riderLocation;
      return trip.copyWith(
        stage: TripStage.fromApi(event.stage),
        riderLocation: updatedLocation,
        eta: event.eta,
        replaceEta: true,
      );
    }).toList();
    if (!changed) return this;
    return OrderTracking(
      orderId: orderId,
      orderStatus: orderStatus,
      trips: updatedTrips,
      customerPinRequired: customerPinRequired,
    );
  }
}

class TripLocationEvent {
  final String orderId;
  final String tripId;
  final TripKind kind;
  final String stage;
  final double? latitude;
  final double? longitude;
  final DateTime recordedAtUtc;
  final TripEta? eta;

  const TripLocationEvent({
    required this.orderId,
    required this.tripId,
    required this.kind,
    required this.stage,
    this.latitude,
    this.longitude,
    required this.recordedAtUtc,
    this.eta,
  });
}

/// UI specification for each server-advertised transition in `nextActions`.
class TailorTransitionActionSpec {
  final OrderStatus target;
  final String buttonLabel;
  final String confirmTitle;
  final String confirmMessage;
  final bool requiresReason;
  final List<String> quickReasons;
  final bool requiresCompletionDate;
  final bool isDestructive;
  final String? postSuccessNotice;

  const TailorTransitionActionSpec({
    required this.target,
    required this.buttonLabel,
    required this.confirmTitle,
    required this.confirmMessage,
    this.requiresReason = false,
    this.quickReasons = const [],
    this.requiresCompletionDate = false,
    this.isDestructive = false,
    this.postSuccessNotice,
  });

  static TailorTransitionActionSpec forMove({
    required OrderStatus currentStatus,
    required OrderStatus target,
  }) {
    switch (target) {
      case OrderStatus.accepted:
        return const TailorTransitionActionSpec(
          target: OrderStatus.accepted,
          buttonLabel: 'Accept order',
          confirmTitle: 'Accept this order?',
          confirmMessage:
              'Accepting lets the customer pay for this order. Do not start work until the status shows Paid.',
          postSuccessNotice:
              "The customer can now pay. Don't start until the order shows Paid.",
        );
      case OrderStatus.cancelled:
        return const TailorTransitionActionSpec(
          target: OrderStatus.cancelled,
          buttonLabel: 'Decline',
          confirmTitle: 'Decline order',
          confirmMessage: 'Tell the customer why you cannot take this order.',
          requiresReason: true,
          quickReasons: [
            'Fully booked',
            "Can't make this design",
            'Other',
          ],
          isDestructive: true,
        );
      case OrderStatus.timelineIssued:
        return const TailorTransitionActionSpec(
          target: OrderStatus.timelineIssued,
          buttonLabel: 'Set completion date',
          confirmTitle: 'Set completion date',
          confirmMessage:
              'Choose when this garment will be ready (after today and within 365 days).',
          requiresCompletionDate: true,
        );
      case OrderStatus.materialReceived:
        return const TailorTransitionActionSpec(
          target: OrderStatus.materialReceived,
          buttonLabel: 'Fabric received',
          confirmTitle: 'Confirm fabric received?',
          confirmMessage:
              'Confirm that the customer has brought the fabric to you.',
        );
      case OrderStatus.cutting:
        return const TailorTransitionActionSpec(
          target: OrderStatus.cutting,
          buttonLabel: 'Start cutting',
          confirmTitle: 'Move to Cutting?',
          confirmMessage: 'Let the customer know you have started cutting.',
        );
      case OrderStatus.sewing:
        if (currentStatus == OrderStatus.fittingQc) {
          return const TailorTransitionActionSpec(
            target: OrderStatus.sewing,
            buttonLabel: 'Back to sewing',
            confirmTitle: 'Send back to sewing',
            confirmMessage: 'Add a short note explaining the adjustment.',
            requiresReason: true,
          );
        }
        if (currentStatus == OrderStatus.rework) {
          return const TailorTransitionActionSpec(
            target: OrderStatus.sewing,
            buttonLabel: 'Start the changes',
            confirmTitle: 'Start the requested changes?',
            confirmMessage:
                'Move this order back into sewing to complete the customer changes.',
          );
        }
        return const TailorTransitionActionSpec(
          target: OrderStatus.sewing,
          buttonLabel: 'Start sewing',
          confirmTitle: 'Move to Sewing?',
          confirmMessage: 'Let the customer know sewing has started.',
        );
      case OrderStatus.fittingQc:
        return const TailorTransitionActionSpec(
          target: OrderStatus.fittingQc,
          buttonLabel: 'Fitting and quality check',
          confirmTitle: 'Move to Fitting and QC?',
          confirmMessage:
              'Confirm the garment is ready for fitting and quality check.',
        );
      case OrderStatus.readyForPickup:
        return const TailorTransitionActionSpec(
          target: OrderStatus.readyForPickup,
          buttonLabel: 'Ready',
          confirmTitle: 'Mark garment as ready?',
          confirmMessage:
              'Take a photo of the finished garment only, with no people in it. The customer will see it.',
        );
      case OrderStatus.delivered:
        return const TailorTransitionActionSpec(
          target: OrderStatus.delivered,
          buttonLabel: 'Customer collected it',
          confirmTitle: 'Confirm customer collection?',
          confirmMessage:
              'Confirm the customer has collected the finished garment from you.',
        );
      case OrderStatus.disputed:
        return const TailorTransitionActionSpec(
          target: OrderStatus.disputed,
          buttonLabel: 'Report a problem',
          confirmTitle: 'Report a problem',
          confirmMessage: 'The order pauses and our team will contact you.',
          requiresReason: true,
          isDestructive: true,
        );
      default:
        return TailorTransitionActionSpec(
          target: target,
          buttonLabel: target.plainLabel,
          confirmTitle: 'Update order status?',
          confirmMessage: 'Move order to ${target.plainLabel}.',
        );
    }
  }
}
