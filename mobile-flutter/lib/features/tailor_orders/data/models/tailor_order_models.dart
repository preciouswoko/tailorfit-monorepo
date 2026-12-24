import '../../../design_ideas/domain/entities/design_idea_entities.dart';
import '../../../measure/data/models/measurement_models.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../../../../shared/entities/gender.dart';

abstract final class TailorOrderModels {
  static DateTime _parseDate(Object? raw) {
    if (raw is String && raw.isNotEmpty) {
      return DateTime.tryParse(raw)?.toUtc() ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
    }
    return DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
  }

  static DateTime? _parseNullableDate(Object? raw) {
    if (raw is String && raw.isNotEmpty) {
      return DateTime.tryParse(raw);
    }
    return null;
  }

  static int _toInt(Object? raw, {int fallback = 0}) {
    if (raw is int) return raw;
    if (raw is num) return raw.toInt();
    if (raw is String) return int.tryParse(raw) ?? fallback;
    return fallback;
  }

  static OrderSummary parseSummary(Map<String, dynamic> json) {
    return OrderSummary(
      orderId: (json['orderId'] ?? '').toString(),
      designId: json['designId'] as String?,
      title: (json['title'] ?? '').toString(),
      status: OrderStatus.fromApi(json['status']?.toString()),
      group: OrderGroup.fromApi(json['group']?.toString()),
      priceMinor: _toInt(json['priceMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      completionDate: _parseNullableDate(json['completionDate']),
      placedAtUtc: _parseDate(json['placedAtUtc']),
      updatedAtUtc: _parseDate(json['updatedAtUtc']),
    );
  }

  static OrderPage parsePage(Map<String, dynamic> json) {
    final rawItems = json['items'] as List<dynamic>? ?? const [];
    return OrderPage(
      items:
          rawItems.whereType<Map<String, dynamic>>().map(parseSummary).toList(),
      page: _toInt(json['page'], fallback: 1),
      pageSize: _toInt(json['pageSize'], fallback: 20),
      total: _toInt(json['total']),
    );
  }

  static OrderEvent parseEvent(Map<String, dynamic> json) {
    return OrderEvent(
      sequence: _toInt(json['sequence'], fallback: 1),
      fromStatus: OrderStatus.tryFromApi(json['fromStatus']?.toString()),
      toStatus: OrderStatus.fromApi(json['toStatus']?.toString()),
      actor: OrderActor.fromApi(json['actor']?.toString()),
      reason: json['reason'] as String?,
      occurredAtUtc: _parseDate(json['occurredAtUtc']),
      actorName: json['actorName'] as String?,
    );
  }

  static List<OrderStatus> _parseNextActions(Object? raw) {
    if (raw is! List) return const [];
    final actions = <OrderStatus>[];
    for (final item in raw) {
      final parsed = OrderStatus.tryFromApi(item?.toString());
      if (parsed != null) actions.add(parsed);
    }
    return actions;
  }

  static CompletionExtension? parseCompletionExtension(Object? raw) {
    if (raw is! Map) return null;
    final json = Map<String, dynamic>.from(raw);
    final previous = _parseNullableDate(json['previousDate']);
    final requested = _parseNullableDate(json['requestedDate']);
    if (previous == null || requested == null) return null;
    return CompletionExtension(
      previousDate: previous,
      requestedDate: requested,
      reason: (json['reason'] ?? '').toString(),
      requestedAtUtc: _parseDate(json['requestedAtUtc']),
      status: ExtensionStatus.fromApi(json['status']?.toString()),
      answeredAtUtc: _parseNullableDate(json['answeredAtUtc'])?.toUtc(),
    );
  }

  static OrderExceptions? parseOrderExceptions(Object? raw) {
    if (raw is! Map) return null;
    final json = Map<String, dynamic>.from(raw);
    return OrderExceptions(
      originalCompletionDate:
          _parseNullableDate(json['originalCompletionDate']),
      extension: parseCompletionExtension(json['extension']),
      canRequestExtension: json['canRequestExtension'] == true,
      lateSinceUtc: _parseNullableDate(json['lateSinceUtc'])?.toUtc(),
      remakesUsed: _toInt(json['remakesUsed']),
      remakesLeft: _toInt(json['remakesLeft'], fallback: 2),
      remakeAllowedUntilUtc:
          _parseNullableDate(json['remakeAllowedUntilUtc'])?.toUtc(),
      cancelledForLateTailor: json['cancelledForLateTailor'] == true,
      remakeDueDate: _parseNullableDate(json['remakeDueDate']),
      finishedLate: json['finishedLate'] == true,
      fabricReturn: parseFabricReturn(json['fabricReturn']),
    );
  }

  static FabricReturn? parseFabricReturn(Object? raw) {
    if (raw is! Map) return null;
    return FabricReturn(
      dueAtUtc: _parseDate(raw['dueAtUtc']),
      photoNeeded: raw['photoNeeded'] == true,
      collectedAtUtc: _parseNullableDate(raw['collectedAtUtc'])?.toUtc(),
      closedAtUtc: _parseNullableDate(raw['closedAtUtc'])?.toUtc(),
      payoutsPaused: raw['payoutsPaused'] == true,
    );
  }

  static List<OrderPhoto> parsePhotos(Object? raw) {
    if (raw is! List) return const [];
    final photos = <OrderPhoto>[];
    for (final json in raw.whereType<Map<String, dynamic>>()) {
      final kind = OrderPhotoKind.tryFromApi(json['kind']?.toString());
      if (kind == null) continue;
      photos.add(
        OrderPhoto(
          kind: kind,
          takenAtUtc: _parseDate(json['takenAtUtc']),
          url: json['url'] as String?,
        ),
      );
    }
    return photos;
  }

  static OrderCollection? parseCollection(Object? raw) {
    if (raw is! Map) return null;
    return OrderCollection(
      codeRequired: raw['codeRequired'] != false,
      code: raw['code']?.toString(),
    );
  }

  static OrderClaimResult parseClaimResult(Map<String, dynamic> json) {
    return OrderClaimResult(
      ticketId: (json['ticketId'] ?? '').toString(),
      orderId: (json['orderId'] ?? '').toString(),
      orderStatus: OrderStatus.fromApi(json['orderStatus']?.toString()),
    );
  }

  static OrderTimeline parseTimeline(Map<String, dynamic> json) {
    final rawEvents = json['events'] as List<dynamic>? ?? const [];
    return OrderTimeline(
      orderId: (json['orderId'] ?? '').toString(),
      title: (json['title'] ?? '').toString(),
      status: OrderStatus.fromApi(json['status']?.toString()),
      priceMinor: _toInt(json['priceMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      requiresMaterialPickup: json['requiresMaterialPickup'] == true,
      completionDate: _parseNullableDate(json['completionDate']),
      nextActions: _parseNextActions(json['nextActions']),
      events:
          rawEvents.whereType<Map<String, dynamic>>().map(parseEvent).toList(),
      exceptions: parseOrderExceptions(json['exceptions']),
      collection: parseCollection(json['collection']),
      photos: parsePhotos(json['photos']),
    );
  }

  static OrderMeasurements? parseMeasurements(Object? raw) {
    if (raw is! Map<String, dynamic>) return null;
    final valuesJson = raw['values'] is Map<String, dynamic>
        ? raw['values'] as Map<String, dynamic>
        : const <String, dynamic>{};
    return OrderMeasurements(
      versionId: (raw['versionId'] ?? '').toString(),
      setId: (raw['setId'] ?? '').toString(),
      setName: raw['setName']?.toString(),
      relationship:
          MeasurementRelationship.tryFromApi(raw['relationship']?.toString()),
      gender: Gender.tryFromApi(raw['gender']),
      number: _toInt(raw['number'], fallback: 1),
      isEstimate: raw['isEstimate'] == true,
      values: MeasurementModels.parseMeasurementValues(valuesJson),
      notes: raw['notes'] as String?,
      unusual: MeasurementModels.parseUnusual(raw['unusual']),
    );
  }

  static OrderLengths? parseLengths(Object? raw) {
    if (raw is! Map) return null;
    final topHem = HemLevel.tryFromApi(raw['topHem']);
    final trouserHem = HemLevel.tryFromApi(raw['trouserHem']);
    if (topHem == null && trouserHem == null) return null;
    return OrderLengths(
      topHem: topHem,
      topLengthCm: (raw['topLengthCm'] as num?)?.toDouble(),
      trouserHem: trouserHem,
      trouserLengthCm: (raw['trouserLengthCm'] as num?)?.toDouble(),
    );
  }

  static OrderDetail parseDetail(Map<String, dynamic> json) {
    final rawEvents = json['events'] as List<dynamic>? ?? const [];
    final rawVoucher = json['tailorVoucher'];
    return OrderDetail(
      orderId: (json['orderId'] ?? '').toString(),
      designId: json['designId'] as String?,
      tailorId: (json['tailorId'] ?? '').toString(),
      title: (json['title'] ?? '').toString(),
      status: OrderStatus.fromApi(json['status']?.toString()),
      group: OrderGroup.fromApi(json['group']?.toString()),
      priceMinor: _toInt(json['priceMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      requiresMaterialPickup: json['requiresMaterialPickup'] == true,
      deliveryMethod:
          DeliveryMethod.fromApi(json['deliveryMethod']?.toString()),
      completionDate: _parseNullableDate(json['completionDate']),
      placedAtUtc: _parseDate(json['placedAtUtc']),
      notes: json['notes'] as String?,
      measurements: parseMeasurements(json['measurements']),
      designSpec: DesignSpec.tryParse(json['designSpec']),
      nextActions: _parseNextActions(json['nextActions']),
      events:
          rawEvents.whereType<Map<String, dynamic>>().map(parseEvent).toList(),
      exceptions: parseOrderExceptions(json['exceptions']),
      designPhotoUrls: (json['designPhotoUrls'] as List<dynamic>? ?? const [])
          .whereType<String>()
          .where((url) => url.isNotEmpty)
          .toList(),
      lengths: parseLengths(json['lengths']),
      tailorVoucher: rawVoucher is Map
          ? OrderTailorVoucher(
              code: (rawVoucher['code'] ?? '').toString(),
              discountMinor: _toInt(rawVoucher['discountMinor']),
            )
          : null,
    );
  }

  static TripEta? parseEta(Object? raw) {
    if (raw is! Map<String, dynamic>) return null;
    return TripEta(
      toward: (raw['toward'] ?? '').toString(),
      distanceMeters: _toInt(raw['distanceMeters']),
      durationSeconds: _toInt(raw['durationSeconds']),
      arrivesAtUtc: _parseDate(raw['arrivesAtUtc']),
      source: (raw['source'] ?? 'Estimate').toString(),
    );
  }

  static TripHandover parseHandover(Map<String, dynamic> json) {
    return TripHandover(
      stage: (json['stage'] ?? '').toString(),
      recordedAtUtc: _parseDate(json['recordedAtUtc']),
      photoUrl: json['photoUrl'] as String?,
    );
  }

  static double? _toDouble(Object? raw) {
    if (raw == null) return null;
    if (raw is double) return raw;
    if (raw is num) return raw.toDouble();
    if (raw is String) return double.tryParse(raw);
    return null;
  }

  static RiderLocation? parseRiderLocation(Object? raw) {
    if (raw is! Map) return null;
    final map = Map<String, dynamic>.from(raw);
    final lat = _toDouble(map['latitude']);
    final lng = _toDouble(map['longitude']);
    if (lat == null || lng == null) return null;
    return RiderLocation(
      latitude: lat,
      longitude: lng,
      recordedAtUtc: _parseDate(map['recordedAtUtc']),
      ageSeconds: _toInt(map['ageSeconds']),
      isStale: map['isStale'] == true,
    );
  }

  static TripTracking parseTripTracking(Map<String, dynamic> json) {
    final rawHandovers = json['handovers'] as List<dynamic>? ?? const [];
    return TripTracking(
      tripId: (json['tripId'] ?? '').toString(),
      kind: TripKind.fromApi(json['kind']?.toString()),
      status: (json['status'] ?? '').toString(),
      stage: TripStage.fromApi(json['stage']?.toString()),
      riderVehicleType: json['riderVehicleType'] as String?,
      handoverCode: json['handoverCode'] as String?,
      riderLocation: parseRiderLocation(json['riderLocation']),
      eta: parseEta(json['eta']),
      pickedUpAtUtc: _parseNullableDate(json['pickedUpAtUtc']),
      completedAtUtc: _parseNullableDate(json['completedAtUtc']),
      handovers: rawHandovers
          .whereType<Map<String, dynamic>>()
          .map(parseHandover)
          .toList(),
      awaitingCustomer: json['awaitingCustomer'] == true,
      searchStartsAtUtc: _parseNullableDate(json['searchStartsAtUtc'])?.toUtc(),
      customerUnavailableAtUtc:
          _parseNullableDate(json['customerUnavailableAtUtc'])?.toUtc(),
      returningToTailor: json['returningToTailor'] == true,
    );
  }

  static OrderTracking parseOrderTracking(Map<String, dynamic> json) {
    final rawTrips = json['trips'] as List<dynamic>? ?? const [];
    return OrderTracking(
      orderId: (json['orderId'] ?? '').toString(),
      orderStatus: (json['orderStatus'] ?? '').toString(),
      trips: rawTrips
          .whereType<Map<String, dynamic>>()
          .map(parseTripTracking)
          .toList(),
      customerPinRequired: json['customerPinRequired'] != false,
    );
  }

  static TripLocationEvent? parseTripLocationEvent(Map<String, dynamic> json) {
    final orderId = (json['orderId'] ?? json['OrderId'] ?? '').toString();
    final tripId = (json['tripId'] ?? json['TripId'] ?? '').toString();
    if (orderId.isEmpty || tripId.isEmpty) return null;
    final etaRaw = json['eta'] ?? json['Eta'];
    return TripLocationEvent(
      orderId: orderId,
      tripId: tripId,
      kind: TripKind.fromApi((json['kind'] ?? json['Kind'])?.toString()),
      stage: (json['stage'] ?? json['Stage'] ?? '').toString(),
      latitude: _toDouble(json['latitude'] ?? json['Latitude']),
      longitude: _toDouble(json['longitude'] ?? json['Longitude']),
      recordedAtUtc: _parseDate(json['recordedAtUtc'] ?? json['RecordedAtUtc']),
      eta: etaRaw is Map ? parseEta(Map<String, dynamic>.from(etaRaw)) : null,
    );
  }
}
