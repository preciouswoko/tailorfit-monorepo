import '../../../design_ideas/domain/entities/design_idea_entities.dart';
import '../../../measure/data/models/measurement_models.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../../tailor_orders/data/models/tailor_order_models.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/checkout_entities.dart';
import '../../../../shared/entities/gender.dart';

abstract final class CheckoutModels {
  static OrderCharges parseOrderCharges(Map<String, dynamic> json) {
    final rawLines = json['lines'] as List? ?? const [];
    final rawDelivery = json['delivery'];
    final rawTax = json['tax'];

    return OrderCharges(
      lines: rawLines
          .whereType<Map>()
          .map((e) => _parseLine(Map<String, dynamic>.from(e)))
          .toList(),
      totalMinor: (json['totalMinor'] as num?)?.toInt() ?? 0,
      taxMinor: (json['taxMinor'] as num?)?.toInt() ?? 0,
      currency: json['currency']?.toString() ?? 'NGN',
      deliveryLegs: (json['deliveryLegs'] as num?)?.toInt() ?? 0,
      delivery: rawDelivery is Map
          ? _parseDelivery(Map<String, dynamic>.from(rawDelivery))
          : null,
      tax: rawTax is Map ? _parseTax(Map<String, dynamic>.from(rawTax)) : null,
      voucherCode: json['voucherCode']?.toString(),
    );
  }

  static OrderChargeLine _parseLine(Map<String, dynamic> json) {
    return OrderChargeLine(
      kind: OrderChargeLineKind.fromApi(json['kind']?.toString()),
      amountMinor: (json['amountMinor'] as num?)?.toInt() ?? 0,
      taxMinor: (json['taxMinor'] as num?)?.toInt() ?? 0,
    );
  }

  static OrderTaxSummary _parseTax(Map<String, dynamic> json) {
    return OrderTaxSummary(
      name: json['name']?.toString() ?? 'VAT',
      countryCode: json['countryCode']?.toString() ?? '',
      rateBps: (json['rateBps'] as num?)?.toInt() ?? 0,
    );
  }

  static OrderDelivery _parseDelivery(Map<String, dynamic> json) {
    final rawTrips = json['trips'] as List? ?? const [];
    return OrderDelivery(
      method: DeliveryMethod.fromApi(json['method']?.toString()),
      express: json['express'] as bool? ?? false,
      trips: rawTrips
          .whereType<Map>()
          .map((e) => _parseTrip(Map<String, dynamic>.from(e)))
          .toList(),
      totalMinor: (json['totalMinor'] as num?)?.toInt() ?? 0,
      extrasBufferMinor: (json['extrasBufferMinor'] as num?)?.toInt() ?? 0,
      extrasPolicy: json['extrasPolicy']?.toString(),
    );
  }

  static OrderDeliveryTrip _parseTrip(Map<String, dynamic> json) {
    return OrderDeliveryTrip(
      kind: CheckoutTripKind.fromApi(json['kind']?.toString()),
      distanceMeters: (json['distanceMeters'] as num?)?.toInt() ?? 0,
      durationSeconds: (json['durationSeconds'] as num?)?.toInt() ?? 0,
      baseMinor: (json['baseMinor'] as num?)?.toInt() ?? 0,
      distanceFeeMinor: (json['distanceFeeMinor'] as num?)?.toInt() ?? 0,
      handlingMinor: (json['handlingMinor'] as num?)?.toInt() ?? 0,
      expressMinor: (json['expressMinor'] as num?)?.toInt() ?? 0,
      longDistanceMinor: (json['longDistanceMinor'] as num?)?.toInt() ?? 0,
      totalMinor: (json['totalMinor'] as num?)?.toInt() ?? 0,
      freeTrip: FreeTripSource.tryFromApi(json['freeTrip']?.toString()),
    );
  }

  static AvailableRider parseAvailableRider(Map<String, dynamic> json) {
    return AvailableRider(
      riderId: json['riderId']?.toString() ?? '',
      displayName: json['displayName']?.toString() ?? 'TailorFit Rider',
      vehicleType: json['vehicleType']?.toString() ?? 'Motorcycle',
      city: json['city']?.toString() ?? '',
      isOnline: json['isOnline'] as bool? ?? false,
      completedTripsWithYou:
          (json['completedTripsWithYou'] as num?)?.toInt() ?? 0,
    );
  }

  static FreeTripsBalance parseFreeTripsBalance(Map<String, dynamic> json) {
    final rawGrants = json['grants'] as List? ?? const [];
    return FreeTripsBalance(
      monthlyAllowance: (json['monthlyAllowance'] as num?)?.toInt() ?? 0,
      monthlyUsed: (json['monthlyUsed'] as num?)?.toInt() ?? 0,
      monthlyLeft: (json['monthlyLeft'] as num?)?.toInt() ?? 0,
      grantedLeft: (json['grantedLeft'] as num?)?.toInt() ?? 0,
      totalLeft: (json['totalLeft'] as num?)?.toInt() ?? 0,
      grants: rawGrants.whereType<Map>().map((entry) {
        final m = Map<String, dynamic>.from(entry);
        return FreeTripGrantBalance(
          grantId: m['grantId']?.toString() ?? '',
          tripsLeft: (m['tripsLeft'] as num?)?.toInt() ?? 0,
          expiresAtUtc: _parseDateTime(m['expiresAtUtc']),
        );
      }).toList(),
    );
  }

  static CustomerOrderDetail parseCustomerOrderDetail(
    Map<String, dynamic> json,
  ) {
    final timeline = TailorOrderModels.parseTimeline(json);
    final rawMeasurements = json['measurements'];
    final rawDeliveryAddr = json['deliveryAddress'];
    final rawPickupAddr = json['materialPickupAddress'];
    final rawCharges = json['charges'];

    OrderMeasurements? measurements;
    if (rawMeasurements is Map) {
      final m = Map<String, dynamic>.from(rawMeasurements);
      final rawValues = m['values'] is Map
          ? Map<String, dynamic>.from(m['values'] as Map)
          : const <String, dynamic>{};
      measurements = OrderMeasurements(
        versionId: m['versionId']?.toString() ?? '',
        setId: m['setId']?.toString() ?? '',
        setName: m['setName']?.toString(),
        relationship:
            MeasurementRelationship.tryFromApi(m['relationship']?.toString()),
        gender: Gender.tryFromApi(m['gender']),
        number: (m['number'] as num?)?.toInt() ?? 1,
        isEstimate: m['isEstimate'] as bool? ?? false,
        values: MeasurementModels.parseMeasurementValues(rawValues),
        notes: m['notes']?.toString(),
      );
    }

    return CustomerOrderDetail(
      orderId: timeline.orderId,
      designId: json['designId']?.toString(),
      tailorId: json['tailorId']?.toString() ?? '',
      title: timeline.title,
      status: timeline.status,
      group: OrderGroup.fromApi(json['group']?.toString()),
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      deliveryMethod:
          DeliveryMethod.fromApi(json['deliveryMethod']?.toString()),
      completionDate: timeline.completionDate,
      placedAtUtc:
          _parseDateTime(json['placedAtUtc']) ?? DateTime.now().toUtc(),
      notes: json['notes']?.toString(),
      measurements: measurements,
      designSpec: DesignSpec.tryParse(json['designSpec']),
      deliveryAddress: rawDeliveryAddr is Map
          ? OrderAddress.fromJson(Map<String, dynamic>.from(rawDeliveryAddr))
          : null,
      materialPickupAddress: rawPickupAddr is Map
          ? OrderAddress.fromJson(Map<String, dynamic>.from(rawPickupAddr))
          : null,
      charges: rawCharges is Map
          ? parseOrderCharges(Map<String, dynamic>.from(rawCharges))
          : null,
      cancellationTermsAcceptedAtUtc:
          _parseDateTime(json['cancellationTermsAcceptedAtUtc']),
      preferredRiderId: json['preferredRiderId']?.toString(),
      nextActions: timeline.nextActions,
      events: timeline.events,
      exceptions: timeline.exceptions,
      lengths: TailorOrderModels.parseLengths(json['lengths']),
      giftCreditMinor: (json['giftCreditMinor'] as num?)?.toInt(),
      giftPayerName: json['giftPayerName']?.toString(),
      balanceDueMinor: (json['balanceDueMinor'] as num?)?.toInt(),
    );
  }

  static DateTime? _parseDateTime(Object? raw) {
    if (raw == null) return null;
    final text = raw.toString().trim();
    if (text.isEmpty) return null;
    return DateTime.tryParse(text);
  }
}
