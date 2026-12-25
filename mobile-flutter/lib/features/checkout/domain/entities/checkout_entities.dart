import '../../../design_ideas/domain/entities/design_idea_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

/// Address with optional map pin matching `OrderAddress` in `contracts/openapi.yaml`.
class OrderAddress {
  final String line;
  final String city;
  final String? region;
  final String countryCode;
  final String? postalCode;
  final String phoneNumber;
  final String? directions;
  final double? latitude;
  final double? longitude;

  const OrderAddress({
    required this.line,
    required this.city,
    this.region,
    required this.countryCode,
    this.postalCode,
    required this.phoneNumber,
    this.directions,
    this.latitude,
    this.longitude,
  });

  bool get hasCoordinates => latitude != null && longitude != null;

  bool get hasBasicFields =>
      line.trim().isNotEmpty &&
      city.trim().isNotEmpty &&
      countryCode.trim().length == 2 &&
      phoneNumber.trim().isNotEmpty;

  String get formattedSummary {
    final parts = <String>[
      if (line.trim().isNotEmpty) line.trim(),
      if (city.trim().isNotEmpty) city.trim(),
      if (region != null && region!.trim().isNotEmpty) region!.trim(),
      if (countryCode.trim().isNotEmpty) countryCode.trim().toUpperCase(),
    ];
    return parts.join(', ');
  }

  OrderAddress copyWith({
    String? line,
    String? city,
    String? region,
    bool clearRegion = false,
    String? countryCode,
    String? postalCode,
    bool clearPostalCode = false,
    String? phoneNumber,
    String? directions,
    bool clearDirections = false,
    double? latitude,
    double? longitude,
    bool clearCoordinates = false,
  }) {
    return OrderAddress(
      line: line ?? this.line,
      city: city ?? this.city,
      region: clearRegion ? null : (region ?? this.region),
      countryCode: countryCode ?? this.countryCode,
      postalCode: clearPostalCode ? null : (postalCode ?? this.postalCode),
      phoneNumber: phoneNumber ?? this.phoneNumber,
      directions: clearDirections ? null : (directions ?? this.directions),
      latitude: clearCoordinates ? null : (latitude ?? this.latitude),
      longitude: clearCoordinates ? null : (longitude ?? this.longitude),
    );
  }

  Map<String, dynamic> toJson() {
    final trimmedRegion = region?.trim();
    final trimmedPostal = postalCode?.trim();
    final trimmedDirections = directions?.trim();
    return <String, dynamic>{
      'line': line.trim(),
      'city': city.trim(),
      if (trimmedRegion != null && trimmedRegion.isNotEmpty)
        'region': trimmedRegion,
      'countryCode': countryCode.trim().toUpperCase(),
      if (trimmedPostal != null && trimmedPostal.isNotEmpty)
        'postalCode': trimmedPostal,
      'phoneNumber': phoneNumber.trim(),
      if (trimmedDirections != null && trimmedDirections.isNotEmpty)
        'directions': trimmedDirections,
      if (latitude != null) 'latitude': latitude,
      if (longitude != null) 'longitude': longitude,
    };
  }

  static OrderAddress fromJson(Map<String, dynamic> json) {
    return OrderAddress(
      line: json['line']?.toString() ?? '',
      city: json['city']?.toString() ?? '',
      region: json['region']?.toString(),
      countryCode: json['countryCode']?.toString() ?? '',
      postalCode: json['postalCode']?.toString(),
      phoneNumber: json['phoneNumber']?.toString() ?? '',
      directions: json['directions']?.toString(),
      latitude: (json['latitude'] as num?)?.toDouble(),
      longitude: (json['longitude'] as num?)?.toDouble(),
    );
  }
}

/// Safe public summary of a verified rider that a customer may optionally
/// choose as their preferred rider at checkout (NDPA-minimal: never contains
/// phone, email, plate, licence or live coordinates).
class AvailableRider {
  final String riderId;
  final String displayName;
  final String vehicleType;
  final String city;
  final bool isOnline;
  final int completedTripsWithYou;

  const AvailableRider({
    required this.riderId,
    required this.displayName,
    required this.vehicleType,
    required this.city,
    required this.isOnline,
    required this.completedTripsWithYou,
  });
}

/// Request payload for `POST /api/orders` and `POST /api/orders/quote`.
class PlaceOrderRequest {
  final String? designId;
  final String? customQuoteId;
  final String measurementVersionId;
  final OrderAddress deliveryAddress;
  final OrderAddress? materialPickupAddress;
  final String? notes;
  final DeliveryMethod deliveryMethod;
  final bool express;
  final bool acceptCancellationTerms;
  final String? preferredRiderId;

  /// The design idea whose chosen catalogue option is [designId] (T38), so the
  /// order keeps the customer's fabric, answers and choice as its design spec.
  final String? designIdeaId;
  final String? voucherCode;

  /// Where the top and trousers should end; null means as in the design.
  final HemLevel? topHem;
  final HemLevel? trouserHem;

  const PlaceOrderRequest({
    this.designId,
    this.customQuoteId,
    required this.measurementVersionId,
    required this.deliveryAddress,
    this.materialPickupAddress,
    this.notes,
    this.deliveryMethod = DeliveryMethod.delivery,
    this.express = false,
    required this.acceptCancellationTerms,
    this.preferredRiderId,
    this.designIdeaId,
    this.voucherCode,
    this.topHem,
    this.trouserHem,
  });

  Map<String, dynamic> toJson() {
    final isSelfPickup = deliveryMethod == DeliveryMethod.selfPickup;
    final trimmedNotes = notes?.trim();
    final trimmedDesign = designId?.trim();
    final trimmedQuote = customQuoteId?.trim();
    final trimmedPreferredRider = preferredRiderId?.trim();
    final trimmedIdea = designIdeaId?.trim();
    return <String, dynamic>{
      if (trimmedDesign != null && trimmedDesign.isNotEmpty)
        'designId': trimmedDesign,
      if (trimmedQuote != null && trimmedQuote.isNotEmpty)
        'customQuoteId': trimmedQuote,
      'measurementVersionId': measurementVersionId,
      'deliveryAddress': deliveryAddress.toJson(),
      'materialPickupAddress':
          isSelfPickup ? null : materialPickupAddress?.toJson(),
      'notes':
          (trimmedNotes == null || trimmedNotes.isEmpty) ? null : trimmedNotes,
      'deliveryMethod': deliveryMethod.apiValue,
      'express': isSelfPickup ? false : express,
      'acceptCancellationTerms': acceptCancellationTerms,
      if (!isSelfPickup &&
          trimmedPreferredRider != null &&
          trimmedPreferredRider.isNotEmpty)
        'preferredRiderId': trimmedPreferredRider,
      if (trimmedDesign != null &&
          trimmedDesign.isNotEmpty &&
          trimmedIdea != null &&
          trimmedIdea.isNotEmpty)
        'designIdeaId': trimmedIdea,
      if (voucherCode != null) 'voucherCode': voucherCode,
      if (topHem != null) 'topHem': topHem!.apiValue,
      if (trouserHem != null) 'trouserHem': trouserHem!.apiValue,
    };
  }
}

enum OrderChargeLineKind {
  garment('Garment', 'Garment'),
  delivery('Delivery', 'Delivery'),
  serviceFee('ServiceFee', 'Service fee'),
  deliveryExtras('DeliveryExtras', 'Refundable delivery buffer'),
  discount('Discount', 'Voucher'),
  other('Other', 'Additional charge');

  final String apiValue;
  final String displayLabel;
  const OrderChargeLineKind(this.apiValue, this.displayLabel);

  static OrderChargeLineKind fromApi(String? raw) {
    for (final value in values) {
      if (value.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return value;
      }
    }
    return OrderChargeLineKind.other;
  }
}

class OrderChargeLine {
  final OrderChargeLineKind kind;
  final int amountMinor;
  final int taxMinor;

  const OrderChargeLine({
    required this.kind,
    required this.amountMinor,
    required this.taxMinor,
  });
}

class OrderTaxSummary {
  final String name;
  final String countryCode;
  final int rateBps;

  const OrderTaxSummary({
    required this.name,
    required this.countryCode,
    required this.rateBps,
  });
}

enum CheckoutTripKind {
  materialPickup('MaterialPickup', 'Fabric pickup'),
  delivery('Delivery', 'Delivery');

  final String apiValue;
  final String label;
  const CheckoutTripKind(this.apiValue, this.label);

  static CheckoutTripKind fromApi(String? raw) {
    for (final value in values) {
      if (value.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return value;
      }
    }
    return CheckoutTripKind.delivery;
  }
}

enum FreeTripSource {
  monthly('Monthly', 'Monthly'),
  grant('Grant', 'Grant');

  final String apiValue;
  final String label;
  const FreeTripSource(this.apiValue, this.label);

  static FreeTripSource? tryFromApi(String? raw) {
    if (raw == null || raw.trim().isEmpty) return null;
    for (final value in values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return null;
  }
}

class OrderDeliveryTrip {
  final CheckoutTripKind kind;
  final int distanceMeters;
  final int durationSeconds;
  final int baseMinor;
  final int distanceFeeMinor;
  final int handlingMinor;
  final int expressMinor;
  final int longDistanceMinor;
  final int totalMinor;
  final FreeTripSource? freeTrip;

  const OrderDeliveryTrip({
    required this.kind,
    required this.distanceMeters,
    required this.durationSeconds,
    required this.baseMinor,
    required this.distanceFeeMinor,
    required this.handlingMinor,
    required this.expressMinor,
    required this.longDistanceMinor,
    required this.totalMinor,
    this.freeTrip,
  });

  String get distanceKmLabel {
    final km = distanceMeters / 1000.0;
    return km >= 10
        ? '${km.toStringAsFixed(0)} km'
        : '${km.toStringAsFixed(1)} km';
  }
}

class OrderDelivery {
  final DeliveryMethod method;
  final bool express;
  final List<OrderDeliveryTrip> trips;
  final int totalMinor;
  final int extrasBufferMinor;
  final String? extrasPolicy;

  const OrderDelivery({
    required this.method,
    required this.express,
    required this.trips,
    required this.totalMinor,
    required this.extrasBufferMinor,
    this.extrasPolicy,
  });
}

class OrderCharges {
  final List<OrderChargeLine> lines;
  final int totalMinor;
  final int taxMinor;
  final String currency;
  final int deliveryLegs;
  final OrderDelivery? delivery;
  final OrderTaxSummary? tax;

  /// The voucher used, if any. Its discount is the negative Discount line.
  final String? voucherCode;

  const OrderCharges({
    required this.lines,
    required this.totalMinor,
    required this.taxMinor,
    required this.currency,
    required this.deliveryLegs,
    this.delivery,
    this.tax,
    this.voucherCode,
  });

  /// What the voucher took off, as a positive amount.
  int get discountMinor => lines
      .where((line) => line.kind == OrderChargeLineKind.discount)
      .fold(0, (sum, line) => sum - line.amountMinor);

  String get taxLabel {
    final trimmed = tax?.name.trim();
    return (trimmed != null && trimmed.isNotEmpty) ? trimmed : 'VAT';
  }
}

class FreeTripGrantBalance {
  final String grantId;
  final int tripsLeft;
  final DateTime? expiresAtUtc;

  const FreeTripGrantBalance({
    required this.grantId,
    required this.tripsLeft,
    this.expiresAtUtc,
  });
}

class FreeTripsBalance {
  final int monthlyAllowance;
  final int monthlyUsed;
  final int monthlyLeft;
  final int grantedLeft;
  final int totalLeft;
  final List<FreeTripGrantBalance> grants;

  const FreeTripsBalance({
    required this.monthlyAllowance,
    required this.monthlyUsed,
    required this.monthlyLeft,
    required this.grantedLeft,
    required this.totalLeft,
    required this.grants,
  });
}

/// Customer-visible order detail matching `OrderDetail` in `contracts/openapi.yaml`.
class CustomerOrderDetail {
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
  final OrderAddress? deliveryAddress;
  final OrderAddress? materialPickupAddress;
  final OrderCharges? charges;
  final DateTime? cancellationTermsAcceptedAtUtc;
  final String? preferredRiderId;
  final List<OrderStatus> nextActions;
  final List<OrderEvent> events;
  final OrderExceptions? exceptions;

  /// The garment lengths the customer picked, or null for "as in the design".
  final OrderLengths? lengths;

  /// Pre-paid wishlist gift credit available for this order, if any.
  final int? giftCreditMinor;

  /// Name of the well-wisher who funded the wishlist gift.
  final String? giftPayerName;

  /// Remaining balance due after applying the wishlist gift.
  final int? balanceDueMinor;

  const CustomerOrderDetail({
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
    this.deliveryAddress,
    this.materialPickupAddress,
    this.charges,
    this.cancellationTermsAcceptedAtUtc,
    this.preferredRiderId,
    required this.nextActions,
    required this.events,
    this.exceptions,
    this.lengths,
    this.giftCreditMinor,
    this.giftPayerName,
    this.balanceDueMinor,
  });

  int get payableTotalMinor => charges?.totalMinor ?? priceMinor;

  int get amountDueMinor => balanceDueMinor ?? payableTotalMinor;

  bool get hasGiftCredit => (giftCreditMinor ?? 0) > 0;

  CustomerOrderDetail withTimeline(OrderTimeline timeline) {
    return CustomerOrderDetail(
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
      deliveryAddress: deliveryAddress,
      materialPickupAddress: materialPickupAddress,
      charges: charges,
      cancellationTermsAcceptedAtUtc: cancellationTermsAcceptedAtUtc,
      preferredRiderId: preferredRiderId,
      nextActions: timeline.nextActions,
      events: timeline.events,
      exceptions: timeline.exceptions ?? exceptions,
      lengths: lengths,
      giftCreditMinor: giftCreditMinor,
      giftPayerName: giftPayerName,
      balanceDueMinor: balanceDueMinor,
    );
  }
}

/// Lightweight cancellation token so domain/presentation can cancel in-flight
/// quotes without depending on Dio.
class CheckoutCancelToken {
  bool _isCancelled = false;
  final List<void Function()> _listeners = [];

  bool get isCancelled => _isCancelled;

  void cancel() {
    if (_isCancelled) return;
    _isCancelled = true;
    for (final listener in List<void Function()>.from(_listeners)) {
      listener();
    }
    _listeners.clear();
  }

  void onCancel(void Function() listener) {
    if (_isCancelled) {
      listener();
    } else {
      _listeners.add(listener);
    }
  }
}

class CheckoutCancelledException implements Exception {
  const CheckoutCancelledException();
}
