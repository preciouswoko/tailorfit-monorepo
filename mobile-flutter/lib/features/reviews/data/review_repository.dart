import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../core/constants/api_paths.dart';
import '../../../core/errors/app_failure.dart';
import '../../../core/network/dio_error_mapper.dart';
import '../domain/entities/review_entities.dart';

abstract interface class ReviewRepository {
  Future<DesignReviewsPage> listDesignReviews(
    String designId, {
    int page = 1,
    int pageSize = 20,
  });

  Future<DesignReview?> getMyOrderReview(String orderId);

  Future<DesignReview> submitOrderReview({
    required String orderId,
    required int rating,
    required ReviewCondition condition,
    String? comment,
  });

  Future<void> uploadReviewPhoto({
    required String orderId,
    required Uint8List bytes,
    required String contentType,
  });

  Future<void> deleteReviewPhoto({
    required String orderId,
    required String photoId,
  });
}

class ReviewRepositoryImpl implements ReviewRepository {
  static const Set<String> allowedPhotoTypes = {
    'image/jpeg',
    'image/png',
    'image/webp',
  };

  final Dio _dio;
  final Dio _uploadDio;

  ReviewRepositoryImpl(this._dio, {Dio? uploadDio})
      : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 30),
                sendTimeout: const Duration(seconds: 60),
                receiveTimeout: const Duration(seconds: 30),
              ),
            );

  @override
  Future<DesignReviewsPage> listDesignReviews(
    String designId, {
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.designReviews(designId),
        queryParameters: {'page': page, 'pageSize': pageSize},
      );
      return DesignReviewsPage.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<DesignReview?> getMyOrderReview(String orderId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.orderReview(orderId),
      );
      return DesignReview.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 404) return null;
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<DesignReview> submitOrderReview({
    required String orderId,
    required int rating,
    required ReviewCondition condition,
    String? comment,
  }) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.orderReview(orderId),
        data: <String, dynamic>{
          'rating': rating,
          'condition': condition.apiValue,
          if (comment != null && comment.trim().isNotEmpty)
            'comment': comment.trim(),
        },
      );
      return DesignReview.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<void> uploadReviewPhoto({
    required String orderId,
    required Uint8List bytes,
    required String contentType,
  }) async {
    final normalized = contentType.trim().toLowerCase() == 'image/heic'
        ? 'image/jpeg'
        : contentType.trim().toLowerCase();
    if (!allowedPhotoTypes.contains(normalized)) {
      throw const ValidationFailure(
        'Please choose a JPEG, PNG, or WebP photo.',
      );
    }

    late final String uploadUrl;
    late final String photoId;
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderReviewPhotos(orderId),
        data: {'contentType': normalized},
      );
      final data = response.data ?? const {};
      uploadUrl = (data['uploadUrl'] as String?) ?? '';
      photoId = (data['photoId'] as String?) ?? '';
    } on DioException catch (e) {
      if (e.response?.statusCode == 503) {
        throw const ServerFailure(
          'Photo storage is unavailable right now. Please try again later.',
          503,
        );
      }
      throw DioErrorMapper.map(e);
    }

    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream.fromIterable([bytes]),
        options: Options(
          contentType: normalized,
          headers: {Headers.contentLengthHeader: bytes.length},
        ),
      );
    } on DioException catch (e) {
      if (photoId.isNotEmpty) {
        try {
          await deleteReviewPhoto(orderId: orderId, photoId: photoId);
        } catch (_) {}
      }
      throw DioErrorMapper.mapUpload(e);
    }
  }

  @override
  Future<void> deleteReviewPhoto({
    required String orderId,
    required String photoId,
  }) async {
    try {
      await _dio.delete<void>(ApiPaths.orderReviewPhoto(orderId, photoId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
