import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/rider_entities.dart';

abstract final class RiderModels {
  static Map<String, dynamic> saveProfileToJson(SaveRiderProfileInput input) {
    final d = input.licenceExpiry;
    final yyyy = d.year.toString().padLeft(4, '0');
    final mm = d.month.toString().padLeft(2, '0');
    final dd = d.day.toString().padLeft(2, '0');
    return {
      'vehicleType': input.vehicleType.apiValue,
      'plateNumber': input.plateNumber.trim(),
      'licenceNumber': input.licenceNumber.trim(),
      'licenceExpiry': '$yyyy-$mm-$dd',
      'city': input.city.trim(),
      'countryCode': input.countryCode.trim().toUpperCase(),
    };
  }

  static RiderProfile profileFromJson(Map<String, dynamic> json) {
    final rawDocs = json['documents'] as List<dynamic>? ?? const [];
    final rawMissing = json['missingDocuments'] as List<dynamic>? ?? const [];
    return RiderProfile(
      riderId: json['riderId']?.toString() ?? '',
      userId: json['userId']?.toString() ?? '',
      vehicleType: VehicleType.fromApi(json['vehicleType']?.toString()),
      plateNumber: json['plateNumber']?.toString() ?? '',
      licenceNumber: json['licenceNumber']?.toString() ?? '',
      licenceExpiry:
          _parseDate(json['licenceExpiry']) ?? DateTime.now().toUtc(),
      city: json['city']?.toString() ?? '',
      countryCode: json['countryCode']?.toString() ?? '',
      status: RiderVerificationStatus.fromApi(json['status']?.toString()),
      rejectionReason: json['rejectionReason']?.toString(),
      isOnline: json['isOnline'] == true,
      onlineSinceUtc: _parseDate(json['onlineSinceUtc']),
      lastLocationPingAtUtc: _parseDate(json['lastLocationPingAtUtc']),
      documents: rawDocs
          .whereType<Map<String, dynamic>>()
          .map(documentFromJson)
          .toList(),
      missingDocuments: rawMissing
          .map((e) => RiderDocumentType.tryFromApi(e?.toString()))
          .whereType<RiderDocumentType>()
          .toList(),
      submittedAtUtc: _parseDate(json['submittedAtUtc']),
      reviewedAtUtc: _parseDate(json['reviewedAtUtc']),
      createdAtUtc: _parseDate(json['createdAtUtc']) ?? DateTime.now().toUtc(),
      updatedAtUtc: _parseDate(json['updatedAtUtc']) ?? DateTime.now().toUtc(),
    );
  }

  static RiderDocument documentFromJson(Map<String, dynamic> json) {
    return RiderDocument(
      documentId: json['documentId']?.toString() ?? '',
      type: RiderDocumentType.fromApi(json['type']?.toString()),
      contentType: json['contentType']?.toString() ?? 'image/jpeg',
      uploadedAtUtc:
          _parseDate(json['uploadedAtUtc']) ?? DateTime.now().toUtc(),
      downloadUrl: json['downloadUrl']?.toString(),
    );
  }

  static RiderDocumentUploadTicket documentUploadTicketFromJson(
    Map<String, dynamic> json,
  ) {
    return RiderDocumentUploadTicket(
      documentId: json['documentId']?.toString() ?? '',
      type: RiderDocumentType.fromApi(json['type']?.toString()),
      uploadUrl: json['uploadUrl']?.toString() ?? '',
    );
  }

  static RiderLocationPingResult locationPingResultFromJson(
    Map<String, dynamic> json,
  ) {
    final now = DateTime.now().toUtc();
    return RiderLocationPingResult(
      riderId: json['riderId']?.toString() ?? '',
      acceptedAtUtc: _parseDate(json['acceptedAtUtc']) ?? now,
      nextPingAfterUtc: _parseDate(json['nextPingAfterUtc']) ??
          now.add(const Duration(seconds: 10)),
    );
  }

  static RiderTripOffer offerFromJson(Map<String, dynamic> json) {
    final now = DateTime.now().toUtc();
    return RiderTripOffer(
      offerId: json['offerId']?.toString() ?? '',
      tripId: json['tripId']?.toString() ?? '',
      orderId: json['orderId']?.toString() ?? '',
      kind: TripKind.fromApi(json['kind']?.toString()),
      fromArea: json['fromArea']?.toString() ?? '',
      toArea: json['toArea']?.toString() ?? '',
      distanceMeters: _parseInt(json['distanceMeters']),
      riderPayMinor: _parseInt(json['riderPayMinor']),
      currency: json['currency']?.toString() ?? 'NGN',
      offeredAtUtc: _parseDate(json['offeredAtUtc']) ?? now,
      expiresAtUtc: _parseDate(json['expiresAtUtc']) ?? now,
    );
  }

  static GoodsToPassOn goodsToPassOnFromJson(Map<String, dynamic> json) {
    return GoodsToPassOn(
      tripId: json['tripId']?.toString() ?? '',
      orderId: json['orderId']?.toString() ?? '',
      kind: TripKind.fromApi(json['kind']?.toString()),
      code: json['code']?.toString() ?? '',
      nextRiderName: json['nextRiderName']?.toString(),
      nextRiderPhone: json['nextRiderPhone']?.toString(),
    );
  }

  static TripOfferAnswer offerAnswerFromJson(Map<String, dynamic> json) {
    final rawTrip = json['trip'];
    return TripOfferAnswer(
      offerId: json['offerId']?.toString() ?? '',
      status: json['status']?.toString() ?? '',
      trip: rawTrip is Map<String, dynamic> ? tripFromJson(rawTrip) : null,
    );
  }

  static RiderTripStop stopFromJson(Map<String, dynamic> json) {
    return RiderTripStop(
      stage: HandoverStage.tryFromApi(json['stage']?.toString()) ??
          HandoverStage.pickup,
      party: HandoverParty.fromApi(json['party']?.toString()),
      name: json['name']?.toString() ?? '',
      addressLine: json['addressLine']?.toString() ?? '',
      city: json['city']?.toString() ?? '',
      region: json['region']?.toString(),
      countryCode: json['countryCode']?.toString() ?? '',
      postalCode: json['postalCode']?.toString(),
      directions: json['directions']?.toString(),
      phoneNumber: json['phoneNumber']?.toString(),
      latitude: _parseDouble(json['latitude']),
      longitude: _parseDouble(json['longitude']),
    );
  }

  static RiderTrip tripFromJson(Map<String, dynamic> json) {
    final rawStops = json['stops'];
    return RiderTrip(
      tripId: json['tripId']?.toString() ?? '',
      orderId: json['orderId']?.toString() ?? '',
      kind: TripKind.fromApi(json['kind']?.toString()),
      status: RiderTripStatus.fromApi(json['status']?.toString()),
      fromArea: json['fromArea']?.toString() ?? '',
      toArea: json['toArea']?.toString() ?? '',
      distanceMeters: _parseInt(json['distanceMeters']),
      riderPayMinor: _parseInt(json['riderPayMinor']),
      currency: json['currency']?.toString() ?? 'NGN',
      assignedAtUtc:
          _parseDate(json['assignedAtUtc']) ?? DateTime.now().toUtc(),
      completedAtUtc: _parseDate(json['completedAtUtc']),
      cancelledAtUtc: _parseDate(json['cancelledAtUtc']),
      nextHandover: HandoverStage.tryFromApi(json['nextHandover']?.toString()),
      pickedUpAtUtc: _parseDate(json['pickedUpAtUtc']),
      droppedOffAtUtc: _parseDate(json['droppedOffAtUtc']),
      handoverLockedUntilUtc: _parseDate(json['handoverLockedUntilUtc']),
      nextHandoverNeedsPin: json['nextHandoverNeedsPin'] is bool
          ? json['nextHandoverNeedsPin'] as bool
          : null,
      stops: rawStops is List
          ? rawStops
              .whereType<Map<String, dynamic>>()
              .map(stopFromJson)
              .toList()
          : null,
    );
  }

  static RiderTripPage tripPageFromJson(Map<String, dynamic> json) {
    final rawItems = json['items'] as List<dynamic>? ?? const [];
    return RiderTripPage(
      items:
          rawItems.whereType<Map<String, dynamic>>().map(tripFromJson).toList(),
      page: _parseInt(json['page'], fallback: 1),
      pageSize: _parseInt(json['pageSize'], fallback: 20),
      total: _parseInt(json['total']),
    );
  }

  static HandoverPhotoUploadTicket handoverPhotoTicketFromJson(
    Map<String, dynamic> json,
  ) {
    return HandoverPhotoUploadTicket(
      photoKey: json['photoKey']?.toString() ?? '',
      uploadUrl: json['uploadUrl']?.toString() ?? '',
    );
  }

  static DateTime? parseDate(Object? value) => _parseDate(value);

  static DateTime? _parseDate(Object? value) {
    if (value == null) return null;
    return DateTime.tryParse(value.toString());
  }

  static int _parseInt(Object? value, {int fallback = 0}) {
    if (value is int) return value;
    if (value is num) return value.toInt();
    return int.tryParse(value?.toString() ?? '') ?? fallback;
  }

  static double _parseDouble(Object? value) {
    if (value is double) return value;
    if (value is num) return value.toDouble();
    return double.tryParse(value?.toString() ?? '') ?? 0;
  }
}
