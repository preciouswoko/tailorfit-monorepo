import 'dart:typed_data';

import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../entities/rider_entities.dart';

abstract interface class RiderRepository {
  /// Returns `null` when the rider has not created a profile yet (HTTP 404).
  Future<RiderProfile?> getMyProfile();

  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input);

  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  });

  Future<void> deleteDocument(String documentId);

  Future<RiderProfile> submitKyc();

  Future<RiderProfile> goOnline();

  Future<RiderProfile> goOffline();

  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  });

  Future<List<RiderTripOffer>> listOffers();

  /// Goods this rider must hand to the rider who has the trip now.
  Future<List<GoodsToPassOn>> listGoodsToPassOn();

  Future<TripOfferAnswer> acceptOffer(String offerId);

  Future<TripOfferAnswer> declineOffer(String offerId);

  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  });

  Future<RiderTrip> getTrip(String tripId);

  /// Requests a pre-signed URL and uploads raw bytes for an optional handover
  /// photo. Returns the `photoKey` to include in [confirmHandover].
  Future<String> uploadHandoverPhoto({
    required String tripId,
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  });

  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  });

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  });

  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  });

  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  });

  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  });
}
