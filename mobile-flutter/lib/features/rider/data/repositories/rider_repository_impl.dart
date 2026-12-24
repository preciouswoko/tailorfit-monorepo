import 'dart:typed_data';

import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/repositories/rider_repository.dart';
import '../datasources/rider_remote_datasource.dart';

class RiderRepositoryImpl implements RiderRepository {
  final RiderRemoteDatasource _remote;

  RiderRepositoryImpl(this._remote);

  @override
  Future<RiderProfile?> getMyProfile() => _remote.getMyProfile();

  @override
  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input) =>
      _remote.saveMyProfile(input);

  @override
  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  }) async {
    final normalized = contentType.trim().toLowerCase();
    final ticket = await _remote.requestDocumentUpload(
      type: type,
      contentType: normalized,
    );
    try {
      await _remote.uploadPresignedBytes(
        uploadUrl: ticket.uploadUrl,
        bytes: bytes,
        contentType: normalized,
      );
    } catch (_) {
      try {
        await _remote.deleteDocument(ticket.documentId);
      } catch (_) {
        // Best-effort cleanup of the orphaned server record.
      }
      rethrow;
    }
  }

  @override
  Future<void> deleteDocument(String documentId) =>
      _remote.deleteDocument(documentId);

  @override
  Future<RiderProfile> submitKyc() => _remote.submitKyc();

  @override
  Future<RiderProfile> goOnline() => _remote.goOnline();

  @override
  Future<RiderProfile> goOffline() => _remote.goOffline();

  @override
  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  }) =>
      _remote.sendLocationPing(latitude: latitude, longitude: longitude);

  @override
  Future<List<RiderTripOffer>> listOffers() => _remote.listOffers();

  @override
  Future<List<GoodsToPassOn>> listGoodsToPassOn() =>
      _remote.listGoodsToPassOn();

  @override
  Future<TripOfferAnswer> acceptOffer(String offerId) =>
      _remote.acceptOffer(offerId);

  @override
  Future<TripOfferAnswer> declineOffer(String offerId) =>
      _remote.declineOffer(offerId);

  @override
  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.listTrips(group: group, page: page, pageSize: pageSize);

  @override
  Future<RiderTrip> getTrip(String tripId) => _remote.getTrip(tripId);

  @override
  Future<String> uploadHandoverPhoto({
    required String tripId,
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  }) async {
    final normalized = contentType.trim().toLowerCase();
    final ticket = await _remote.requestHandoverPhotoUpload(
      tripId: tripId,
      stage: stage,
      contentType: normalized,
    );
    await _remote.uploadPresignedBytes(
      uploadUrl: ticket.uploadUrl,
      bytes: bytes,
      contentType: normalized,
    );
    return ticket.photoKey;
  }

  @override
  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) =>
      _remote.confirmHandover(tripId: tripId, stage: stage, input: input);

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) =>
      _remote.createSupportTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) =>
      _remote.raiseOrderDispute(orderId: orderId, reason: reason);

  @override
  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) =>
      _remote.reportCustomerUnavailable(
        tripId: tripId,
        latitude: latitude,
        longitude: longitude,
        note: note,
      );

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      _remote.fileClaim(orderId: orderId, request: request);
}
