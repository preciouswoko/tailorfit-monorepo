import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../tailor_orders/data/models/tailor_order_models.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/rider_entities.dart';
import '../models/rider_models.dart';

class RiderRemoteDatasource {
  static const String uploadsUnavailableMessage =
      'Photo storage is unavailable right now. Please try again later.';

  static const Set<String> allowedDocumentContentTypes = {
    'image/jpeg',
    'image/png',
    'image/webp',
  };

  static const Set<String> allowedHandoverPhotoContentTypes = {
    'image/jpeg',
    'image/png',
    'image/webp',
    'image/heic',
  };

  final Dio _dio;
  final Dio _uploadDio;

  RiderRemoteDatasource(
    this._dio, {
    Dio? uploadDio,
  }) : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 20),
                sendTimeout: const Duration(seconds: 45),
                receiveTimeout: const Duration(seconds: 20),
              ),
            );

  Future<RiderProfile?> getMyProfile() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(ApiPaths.riderMe);
      return RiderModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 404) return null;
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.riderMe,
        data: RiderModels.saveProfileToJson(input),
      );
      return RiderModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderDocumentUploadTicket> requestDocumentUpload({
    required RiderDocumentType type,
    required String contentType,
  }) async {
    final normalizedType = contentType.trim().toLowerCase();
    if (!allowedDocumentContentTypes.contains(normalizedType)) {
      throw const ValidationFailure(
        'Please upload a JPEG, PNG, or WebP photo.',
      );
    }
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeDocuments,
        data: {
          'type': type.apiValue,
          'contentType': normalizedType,
        },
      );
      return RiderModels.documentUploadTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<void> deleteDocument(String documentId) async {
    try {
      await _dio.delete<void>(ApiPaths.riderMeDocument(documentId));
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<RiderProfile> submitKyc() async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeKycSubmit,
      );
      return RiderModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<RiderProfile> goOnline() async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeOnline,
      );
      return RiderModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderProfile> goOffline() async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeOffline,
      );
      return RiderModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeLocation,
        data: {
          'latitude': latitude,
          'longitude': longitude,
        },
      );
      return RiderModels.locationPingResultFromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 429) {
        final data = e.response?.data;
        DateTime? nextPingAfterUtc;
        if (data is Map<String, dynamic>) {
          nextPingAfterUtc = RiderModels.parseDate(data['nextPingAfterUtc']);
        }
        nextPingAfterUtc ??= _parseRetryAfterHeader(e.response?.headers);
        final mapped = DioErrorMapper.map(e);
        throw RiderLocationRateLimitedFailure(
          mapped.message,
          nextPingAfterUtc: nextPingAfterUtc,
        );
      }
      throw DioErrorMapper.map(e);
    }
  }

  Future<List<RiderTripOffer>> listOffers() async {
    try {
      final response = await _dio.get<List<dynamic>>(ApiPaths.riderMeOffers);
      final raw = response.data ?? const [];
      return raw
          .whereType<Map<String, dynamic>>()
          .map(RiderModels.offerFromJson)
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<List<GoodsToPassOn>> listGoodsToPassOn() async {
    try {
      final response =
          await _dio.get<List<dynamic>>(ApiPaths.riderMeGoodsToPassOn);
      return (response.data ?? const [])
          .whereType<Map<String, dynamic>>()
          .map(RiderModels.goodsToPassOnFromJson)
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TripOfferAnswer> acceptOffer(String offerId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeOfferAccept(offerId),
      );
      return RiderModels.offerAnswerFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TripOfferAnswer> declineOffer(String offerId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeOfferDecline(offerId),
      );
      return RiderModels.offerAnswerFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.riderMeTrips,
        queryParameters: {
          if (group != null) 'group': group.apiValue,
          'page': page,
          'pageSize': pageSize,
        },
      );
      return RiderModels.tripPageFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderTrip> getTrip(String tripId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.riderMeTrip(tripId),
      );
      return RiderModels.tripFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<HandoverPhotoUploadTicket> requestHandoverPhotoUpload({
    required String tripId,
    required HandoverStage stage,
    required String contentType,
  }) async {
    final normalizedType = contentType.trim().toLowerCase();
    if (!allowedHandoverPhotoContentTypes.contains(normalizedType)) {
      throw const ValidationFailure(
        'Please upload a JPEG, PNG, WebP, or HEIC photo.',
      );
    }
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeTripHandoverPhoto(tripId, stage.urlSegment),
        data: {'contentType': normalizedType},
      );
      return RiderModels.handoverPhotoTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeTripHandover(tripId, stage.urlSegment),
        data: input.toJson(),
      );
      return RiderModels.tripFromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 429) {
        final data = e.response?.data;
        DateTime? lockedUntil;
        if (data is Map<String, dynamic>) {
          lockedUntil = RiderModels.parseDate(data['handoverLockedUntilUtc']);
        }
        lockedUntil ??= _parseRetryAfterHeader(e.response?.headers);
        final mapped = DioErrorMapper.map(e);
        throw HandoverLockedFailure(
          mapped.message,
          handoverLockedUntilUtc: lockedUntil,
        );
      }
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.supportTickets,
        data: {
          'orderId': orderId,
          'subject': subject.trim(),
          'description': description.trim(),
        },
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.orderTransitions(orderId),
        data: {
          'to': 'Disputed',
          'reason': reason.trim(),
        },
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) async {
    final trimmedNote = note?.trim();
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.riderMeTripCustomerUnavailable(tripId),
        data: <String, dynamic>{
          'latitude': latitude,
          'longitude': longitude,
          if (trimmedNote != null && trimmedNote.isNotEmpty)
            'note': trimmedNote,
        },
      );
      return RiderModels.tripFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderClaims(orderId),
        data: request.toJson(),
      );
      return TailorOrderModels.parseClaimResult(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  /// Uploads raw bytes directly to a pre-signed R2 URL without auth headers,
  /// matching the exact [contentType] requested when creating the upload URL.
  Future<void> uploadPresignedBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream.fromIterable([bytes]),
        options: Options(
          contentType: contentType,
          headers: {
            Headers.contentLengthHeader: bytes.length,
          },
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
  }

  DateTime? _parseRetryAfterHeader(Headers? headers) {
    final raw = headers?.value('retry-after');
    if (raw == null) return null;
    final seconds = int.tryParse(raw.trim());
    if (seconds != null && seconds > 0) {
      return DateTime.now().toUtc().add(Duration(seconds: seconds));
    }
    return DateTime.tryParse(raw.trim());
  }

  AppFailure _mapStorageError(DioException error) {
    if (error.response?.statusCode == 503) {
      return const ServerFailure(uploadsUnavailableMessage, 503);
    }
    return DioErrorMapper.map(error);
  }
}
