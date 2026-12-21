import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/custom_request_entities.dart';

class CustomRequestRemoteDatasource {
  final Dio _dio;
  final Dio _uploadDio;

  CustomRequestRemoteDatasource(this._dio, {Dio? uploadDio})
      : _uploadDio = uploadDio ?? Dio();

  Future<CustomRequestDetail> createDraft(CreateCustomRequestInput input) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.customRequests,
        data: input.toJson(),
      );
      return CustomRequestDetail.fromJson(
        response.data ?? const <String, dynamic>{},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomRequestPhotoUploadSlot> requestPhotoUpload({
    required String requestId,
    required String contentType,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.customRequestPhotos(requestId),
        data: <String, dynamic>{'contentType': contentType},
      );
      final data = response.data ?? const <String, dynamic>{};
      return CustomRequestPhotoUploadSlot(
        photoId: data['photoId']?.toString() ?? '',
        uploadUrl: data['uploadUrl']?.toString() ?? '',
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> uploadPhotoBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream.fromIterable(<List<int>>[bytes]),
        options: Options(
          headers: <String, dynamic>{
            Headers.contentTypeHeader: contentType,
            Headers.contentLengthHeader: bytes.length,
          },
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
  }

  Future<void> deletePhoto({
    required String requestId,
    required String photoId,
  }) async {
    try {
      await _dio.delete<void>(
        ApiPaths.customRequestPhoto(requestId, photoId),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PublishCustomRequestResult> publishRequest(String requestId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.customRequestPublish(requestId),
      );
      final data = response.data ?? const <String, dynamic>{};
      return PublishCustomRequestResult(
        request: CustomRequestDetail.fromJson(
          (data['request'] as Map<String, dynamic>?) ??
              const <String, dynamic>{},
        ),
        searchedRadiusKm:
            (data['searchedRadiusKm'] as num?)?.toDouble() ?? 10.0,
        widened: data['widened'] as bool? ?? false,
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomRequestDetail> closeRequest(String requestId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.customRequestClose(requestId),
      );
      return CustomRequestDetail.fromJson(
        response.data ?? const <String, dynamic>{},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomRequestPage> listMyRequests({
    String? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.customRequestsMe,
        queryParameters: <String, dynamic>{
          if (status != null && status.isNotEmpty) 'status': status,
          'page': page,
          'pageSize': pageSize,
        },
      );
      final data = response.data ?? const <String, dynamic>{};
      final items = ((data['items'] as List<dynamic>?) ?? const [])
          .whereType<Map<String, dynamic>>()
          .map(CustomRequestSummary.fromJson)
          .toList();
      return CustomRequestPage(
        items: items,
        page: (data['page'] as num?)?.toInt() ?? page,
        pageSize: (data['pageSize'] as num?)?.toInt() ?? pageSize,
        total: (data['total'] as num?)?.toInt() ?? items.length,
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomRequestDetail> getRequestDetail(String requestId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.customRequest(requestId),
      );
      return CustomRequestDetail.fromJson(
        response.data ?? const <String, dynamic>{},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorCustomRequestBoardPage> listTailorBoard({
    bool? hasMaterial,
    String? category,
    bool quotedOnly = false,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.customRequestsBoard,
        queryParameters: <String, dynamic>{
          if (hasMaterial != null) 'hasMaterial': hasMaterial,
          if (category != null && category.isNotEmpty) 'category': category,
          if (quotedOnly) 'quotedOnly': true,
          'page': page,
          'pageSize': pageSize,
        },
      );
      final data = response.data ?? const <String, dynamic>{};
      final items = ((data['items'] as List<dynamic>?) ?? const [])
          .whereType<Map<String, dynamic>>()
          .map(TailorCustomRequestItem.fromJson)
          .toList();
      return TailorCustomRequestBoardPage(
        items: items,
        page: (data['page'] as num?)?.toInt() ?? page,
        pageSize: (data['pageSize'] as num?)?.toInt() ?? pageSize,
        total: (data['total'] as num?)?.toInt() ?? items.length,
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomRequestQuote> submitQuote({
    required String requestId,
    required SubmitCustomQuoteInput input,
  }) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.customRequestMyQuote(requestId),
        data: input.toJson(),
      );
      return CustomRequestQuote.fromJson(
        response.data ?? const <String, dynamic>{},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> withdrawQuote(String requestId) async {
    try {
      await _dio.delete<void>(
        ApiPaths.customRequestMyQuote(requestId),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
