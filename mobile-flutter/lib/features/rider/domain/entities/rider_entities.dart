import '../../../../core/errors/app_failure.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

/// Rider delivery vehicle matching `VehicleType` in `contracts/openapi.yaml`.
enum VehicleType {
  motorcycle('Motorcycle', 'Motorcycle'),
  bicycle('Bicycle', 'Bicycle'),
  car('Car', 'Car');

  final String apiValue;
  final String label;
  const VehicleType(this.apiValue, this.label);

  static VehicleType fromApi(String? raw) {
    for (final v in values) {
      if (v.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return v;
    }
    return VehicleType.motorcycle;
  }
}

/// Rider KYC document type matching `RiderDocumentType` in `contracts/openapi.yaml`.
enum RiderDocumentType {
  licencePhoto('LicencePhoto', 'Driving licence photo'),
  vehiclePhoto('VehiclePhoto', 'Vehicle photo (plate visible)');

  final String apiValue;
  final String label;
  const RiderDocumentType(this.apiValue, this.label);

  static RiderDocumentType? tryFromApi(String? raw) {
    if (raw == null) return null;
    for (final v in values) {
      if (v.apiValue.toLowerCase() == raw.trim().toLowerCase()) return v;
    }
    return null;
  }

  static RiderDocumentType fromApi(String? raw) =>
      tryFromApi(raw) ?? RiderDocumentType.licencePhoto;
}

/// Rider KYC verification status matching `VerificationStatus`.
enum RiderVerificationStatus {
  draft('Draft', 'Draft'),
  pending('Pending', 'Under review'),
  verified('Verified', 'Verified'),
  rejected('Rejected', 'Changes requested');

  final String apiValue;
  final String label;
  const RiderVerificationStatus(this.apiValue, this.label);

  static RiderVerificationStatus fromApi(String? raw) {
    for (final v in values) {
      if (v.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return v;
    }
    return RiderVerificationStatus.draft;
  }

  bool get canEditDocuments =>
      this == RiderVerificationStatus.draft ||
      this == RiderVerificationStatus.rejected;
}

class RiderDocument {
  final String documentId;
  final RiderDocumentType type;
  final String contentType;
  final DateTime uploadedAtUtc;
  final String? downloadUrl;

  const RiderDocument({
    required this.documentId,
    required this.type,
    required this.contentType,
    required this.uploadedAtUtc,
    this.downloadUrl,
  });
}

class RiderProfile {
  final String riderId;
  final String userId;
  final VehicleType vehicleType;
  final String plateNumber;
  final String licenceNumber;
  final DateTime licenceExpiry;
  final String city;
  final String countryCode;
  final RiderVerificationStatus status;
  final String? rejectionReason;
  final bool isOnline;
  final DateTime? onlineSinceUtc;
  final DateTime? lastLocationPingAtUtc;
  final List<RiderDocument> documents;
  final List<RiderDocumentType> missingDocuments;
  final DateTime? submittedAtUtc;
  final DateTime? reviewedAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const RiderProfile({
    required this.riderId,
    required this.userId,
    required this.vehicleType,
    required this.plateNumber,
    required this.licenceNumber,
    required this.licenceExpiry,
    required this.city,
    required this.countryCode,
    required this.status,
    this.rejectionReason,
    required this.isOnline,
    this.onlineSinceUtc,
    this.lastLocationPingAtUtc,
    required this.documents,
    required this.missingDocuments,
    this.submittedAtUtc,
    this.reviewedAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  bool get isVerified => status == RiderVerificationStatus.verified;

  bool get isLicenceExpired {
    final now = DateTime.now().toUtc();
    final todayUtc = DateTime.utc(now.year, now.month, now.day);
    final expiryDate = DateTime.utc(
      licenceExpiry.year,
      licenceExpiry.month,
      licenceExpiry.day,
    );
    return !expiryDate.isAfter(todayUtc);
  }

  RiderDocument? documentOfType(RiderDocumentType type) {
    for (final doc in documents) {
      if (doc.type == type) return doc;
    }
    return null;
  }

  RiderProfile copyWith({
    bool? isOnline,
    DateTime? onlineSinceUtc,
    DateTime? lastLocationPingAtUtc,
  }) {
    return RiderProfile(
      riderId: riderId,
      userId: userId,
      vehicleType: vehicleType,
      plateNumber: plateNumber,
      licenceNumber: licenceNumber,
      licenceExpiry: licenceExpiry,
      city: city,
      countryCode: countryCode,
      status: status,
      rejectionReason: rejectionReason,
      isOnline: isOnline ?? this.isOnline,
      onlineSinceUtc: onlineSinceUtc ?? this.onlineSinceUtc,
      lastLocationPingAtUtc:
          lastLocationPingAtUtc ?? this.lastLocationPingAtUtc,
      documents: documents,
      missingDocuments: missingDocuments,
      submittedAtUtc: submittedAtUtc,
      reviewedAtUtc: reviewedAtUtc,
      createdAtUtc: createdAtUtc,
      updatedAtUtc: updatedAtUtc,
    );
  }
}

class SaveRiderProfileInput {
  final VehicleType vehicleType;
  final String plateNumber;
  final String licenceNumber;
  final DateTime licenceExpiry;
  final String city;
  final String countryCode;

  const SaveRiderProfileInput({
    required this.vehicleType,
    required this.plateNumber,
    required this.licenceNumber,
    required this.licenceExpiry,
    required this.city,
    required this.countryCode,
  });
}

class RiderDocumentUploadTicket {
  final String documentId;
  final RiderDocumentType type;
  final String uploadUrl;

  const RiderDocumentUploadTicket({
    required this.documentId,
    required this.type,
    required this.uploadUrl,
  });
}

class RiderCoords {
  final double latitude;
  final double longitude;

  const RiderCoords({
    required this.latitude,
    required this.longitude,
  });
}

class RiderLocationPingResult {
  final String riderId;
  final DateTime acceptedAtUtc;
  final DateTime nextPingAfterUtc;

  const RiderLocationPingResult({
    required this.riderId,
    required this.acceptedAtUtc,
    required this.nextPingAfterUtc,
  });
}

/// HTTP 429 on `POST /api/riders/me/location` carrying `nextPingAfterUtc`.
final class RiderLocationRateLimitedFailure extends RateLimitedFailure {
  final DateTime? nextPingAfterUtc;

  const RiderLocationRateLimitedFailure(
    super.message, {
    this.nextPingAfterUtc,
  });
}

/// HTTP 429 on `POST /api/riders/me/trips/{tripId}/handovers/{stage}` carrying
/// `handoverLockedUntilUtc`.
final class HandoverLockedFailure extends RateLimitedFailure {
  final DateTime? handoverLockedUntilUtc;

  const HandoverLockedFailure(
    super.message, {
    this.handoverLockedUntilUtc,
  });
}

enum RiderTripGroup {
  active('Active', 'Active'),
  completed('Completed', 'Completed'),
  cancelled('Cancelled', 'Cancelled');

  final String apiValue;
  final String label;
  const RiderTripGroup(this.apiValue, this.label);
}

enum RiderTripStatus {
  searching('Searching', 'Searching'),
  offered('Offered', 'Offered'),
  assigned('Assigned', 'Assigned'),
  completed('Completed', 'Completed'),
  cancelled('Cancelled', 'Cancelled');

  final String apiValue;
  final String label;
  const RiderTripStatus(this.apiValue, this.label);

  static RiderTripStatus fromApi(String? raw) {
    for (final v in values) {
      if (v.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return v;
    }
    return RiderTripStatus.assigned;
  }
}

enum HandoverStage {
  /// Taking the goods from the rider who had the trip before.
  transfer('Transfer', 'transfer', 'Take over'),
  pickup('Pickup', 'pickup', 'Pickup'),
  dropoff('Dropoff', 'dropoff', 'Drop-off');

  final String apiValue;
  final String urlSegment;
  final String label;
  const HandoverStage(this.apiValue, this.urlSegment, this.label);

  static HandoverStage? tryFromApi(String? raw) {
    if (raw == null) return null;
    for (final v in values) {
      if (v.apiValue.toLowerCase() == raw.trim().toLowerCase() ||
          v.urlSegment == raw.trim().toLowerCase()) {
        return v;
      }
    }
    return null;
  }
}

enum HandoverParty {
  customer('Customer', 'Customer'),
  tailor('Tailor', 'Tailor'),
  rider('Rider', 'Rider');

  final String apiValue;
  final String label;
  const HandoverParty(this.apiValue, this.label);

  static HandoverParty fromApi(String? raw) {
    for (final v in values) {
      if (v.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return v;
    }
    return HandoverParty.customer;
  }
}

/// Goods this rider still has after the trip was given to another rider. They
/// read [code] out only when handing the goods over.
class GoodsToPassOn {
  final String tripId;
  final String orderId;
  final TripKind kind;
  final String code;

  /// Null until another rider has taken the trip.
  final String? nextRiderName;
  final String? nextRiderPhone;

  const GoodsToPassOn({
    required this.tripId,
    required this.orderId,
    required this.kind,
    required this.code,
    this.nextRiderName,
    this.nextRiderPhone,
  });
}

/// Rider-facing label for a trip kind, including T29 `Return` and
/// `FabricReturn` with a safe fallback for unknown values.
String riderTripKindLabel(TripKind kind) => switch (kind) {
      TripKind.materialPickup => 'Fabric pickup',
      TripKind.delivery => 'Garment delivery',
      TripKind.returnTrip => 'Remake collection (customer → tailor)',
      TripKind.fabricReturn => 'Fabric return (tailor → customer)',
      TripKind.unknown => 'Delivery trip',
    };

class RiderTripOffer {
  final String offerId;
  final String tripId;
  final String orderId;
  final TripKind kind;
  final String fromArea;
  final String toArea;
  final int distanceMeters;
  final int riderPayMinor;
  final String currency;
  final DateTime offeredAtUtc;
  final DateTime expiresAtUtc;

  const RiderTripOffer({
    required this.offerId,
    required this.tripId,
    required this.orderId,
    required this.kind,
    required this.fromArea,
    required this.toArea,
    required this.distanceMeters,
    required this.riderPayMinor,
    required this.currency,
    required this.offeredAtUtc,
    required this.expiresAtUtc,
  });

  String get riderKindLabel => riderTripKindLabel(kind);

  bool isExpiredAt(DateTime nowUtc) => !expiresAtUtc.toUtc().isAfter(nowUtc);

  int secondsRemainingAt(DateTime nowUtc) {
    final diff = expiresAtUtc.toUtc().difference(nowUtc).inSeconds;
    return diff > 0 ? diff : 0;
  }
}

class TripOfferAnswer {
  final String offerId;
  final String status;
  final RiderTrip? trip;

  const TripOfferAnswer({
    required this.offerId,
    required this.status,
    this.trip,
  });
}

class RiderTripStop {
  final HandoverStage stage;
  final HandoverParty party;
  final String name;
  final String addressLine;
  final String city;
  final String? region;
  final String countryCode;
  final String? postalCode;
  final String? directions;
  final String? phoneNumber;
  final double latitude;
  final double longitude;

  const RiderTripStop({
    required this.stage,
    required this.party,
    required this.name,
    required this.addressLine,
    required this.city,
    this.region,
    required this.countryCode,
    this.postalCode,
    this.directions,
    this.phoneNumber,
    required this.latitude,
    required this.longitude,
  });

  bool get hasPhoneNumber =>
      phoneNumber != null && phoneNumber!.trim().isNotEmpty;

  String get formattedLocation {
    final parts = <String>[
      addressLine.trim(),
      city.trim(),
      if (region != null && region!.trim().isNotEmpty) region!.trim(),
    ].where((p) => p.isNotEmpty).toList();
    return parts.join(', ');
  }
}

class RiderTrip {
  final String tripId;
  final String orderId;
  final TripKind kind;
  final RiderTripStatus status;
  final String fromArea;
  final String toArea;
  final int distanceMeters;
  final int riderPayMinor;
  final String currency;
  final DateTime assignedAtUtc;
  final DateTime? completedAtUtc;
  final DateTime? cancelledAtUtc;
  final HandoverStage? nextHandover;
  final DateTime? pickedUpAtUtc;
  final DateTime? droppedOffAtUtc;
  final DateTime? handoverLockedUntilUtc;
  final bool? nextHandoverNeedsPin;
  final List<RiderTripStop>? stops;

  const RiderTrip({
    required this.tripId,
    required this.orderId,
    required this.kind,
    required this.status,
    required this.fromArea,
    required this.toArea,
    required this.distanceMeters,
    required this.riderPayMinor,
    required this.currency,
    required this.assignedAtUtc,
    this.completedAtUtc,
    this.cancelledAtUtc,
    this.nextHandover,
    this.pickedUpAtUtc,
    this.droppedOffAtUtc,
    this.handoverLockedUntilUtc,
    this.nextHandoverNeedsPin,
    this.stops,
  });

  String get riderKindLabel => riderTripKindLabel(kind);

  bool get isAssigned => status == RiderTripStatus.assigned;

  /// True while the rider has collected the fabric/garment and has not yet
  /// handed it over at drop-off.
  bool get isCarryingGoods =>
      isAssigned &&
      pickedUpAtUtc != null &&
      droppedOffAtUtc == null &&
      nextHandover != HandoverStage.transfer;

  /// True when the rider's next active handover is at the customer's stop
  /// (`Delivery` drop-off, `MaterialPickup` pickup, `Return` pickup, or
  /// `FabricReturn` drop-off). Automatically false once a missed delivery
  /// switches to returning to the tailor (`dropoff.party == Tailor`).
  bool get isAtCustomerStop {
    if (!isAssigned || nextHandover == null) return false;
    final stop = stopForStage(nextHandover!);
    if (stop != null) return stop.party == HandoverParty.customer;
    return switch ((kind, nextHandover!)) {
      (TripKind.materialPickup, HandoverStage.pickup) ||
      (TripKind.returnTrip, HandoverStage.pickup) ||
      (TripKind.delivery, HandoverStage.dropoff) ||
      (TripKind.fabricReturn, HandoverStage.dropoff) =>
        true,
      _ => false,
    };
  }

  /// True when a `Delivery` or `FabricReturn` trip turned back to the tailor's
  /// workshop because the customer was unavailable (both pickup and drop-off
  /// stops are at the `Tailor`).
  bool get isReturningToTailor {
    if (!isAssigned || nextHandover != HandoverStage.dropoff) return false;
    if (kind != TripKind.delivery && kind != TripKind.fabricReturn) {
      return false;
    }
    final pickup = stopForStage(HandoverStage.pickup);
    final dropoff = stopForStage(HandoverStage.dropoff);
    return dropoff != null &&
        dropoff.party == HandoverParty.tailor &&
        (pickup == null || pickup.party == HandoverParty.tailor);
  }

  RiderTripStop? stopForStage(HandoverStage stage) {
    final list = stops;
    if (list == null) return null;
    for (final stop in list) {
      if (stop.stage == stage) return stop;
    }
    return null;
  }
}

class RiderTripPage {
  final List<RiderTrip> items;
  final int page;
  final int pageSize;
  final int total;

  const RiderTripPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class HandoverPhotoUploadTicket {
  final String photoKey;
  final String uploadUrl;

  const HandoverPhotoUploadTicket({
    required this.photoKey,
    required this.uploadUrl,
  });
}

class ConfirmHandoverInput {
  /// 4-digit handover code read out by the customer or tailor. Never log or persist.
  final String? code;
  final String? photoKey;
  final double? latitude;
  final double? longitude;

  const ConfirmHandoverInput({
    this.code,
    this.photoKey,
    this.latitude,
    this.longitude,
  });

  Map<String, dynamic> toJson() {
    final hasCoords = latitude != null && longitude != null;
    return <String, dynamic>{
      if (code != null && code!.trim().isNotEmpty) 'code': code!.trim(),
      if (photoKey != null && photoKey!.trim().isNotEmpty)
        'photoKey': photoKey!.trim(),
      if (hasCoords) 'latitude': latitude,
      if (hasCoords) 'longitude': longitude,
    };
  }
}
