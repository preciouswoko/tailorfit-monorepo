import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../models/tailor_order_models.dart';

class TailorOrdersRemoteDatasource {
  final Dio _dio;

  /// Sends photos straight to storage, without our auth headers.
  final Dio _uploadDio;

  TailorOrdersRemoteDatasource(this._dio, {Dio? uploadDio})
      : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 20),
                sendTimeout: const Duration(seconds: 45),
                receiveTimeout: const Duration(seconds: 20),
              ),
            );

  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.ordersMe,
        queryParameters: {
          if (group != null) 'group': group.apiValue,
          'page': page < 1 ? 1 : page,
          'pageSize': pageSize.clamp(1, 50),
        },
      );
      return TailorOrderModels.parsePage(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderDetail> getOrderDetail(String orderId) async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.order(orderId));
      return TailorOrderModels.parseDetail(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderTimeline> getOrderTimeline(String orderId) async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.orderTimeline(orderId));
      return TailorOrderModels.parseTimeline(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderTransitions(orderId),
        data: request.toJson(),
      );
      return TailorOrderModels.parseTimeline(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  /// Uploads a proof photo and returns the key to send with the request it
  /// proves.
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) async {
    final String photoKey;
    final String uploadUrl;
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderPhotos(orderId),
        data: <String, dynamic>{
          'kind': kind.apiValue,
          'contentType': contentType,
        },
      );
      photoKey = (response.data?['photoKey'] ?? '').toString();
      uploadUrl = (response.data?['uploadUrl'] ?? '').toString();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream.fromIterable([bytes]),
        options: Options(
          contentType: contentType,
          headers: {Headers.contentLengthHeader: bytes.length},
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
    return photoKey;
  }

  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderFabricReturnPhoto(orderId),
        data: <String, dynamic>{'photoKey': photoKey},
      );
      return TailorOrderModels.parseTimeline(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderTracking> getOrderTracking(String orderId) async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.orderTracking(orderId));
      return TailorOrderModels.parseOrderTracking(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  }) async {
    final y = newCompletionDate.year.toString().padLeft(4, '0');
    final m = newCompletionDate.month.toString().padLeft(2, '0');
    final d = newCompletionDate.day.toString().padLeft(2, '0');
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderExtension(orderId),
        data: <String, dynamic>{
          'newCompletionDate': '$y-$m-$d',
          'reason': reason.trim(),
        },
      );
      return TailorOrderModels.parseTimeline(response.data ?? const {});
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
}
