import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../models/tailor_studio_models.dart';

class TailorStudioRemoteDatasource {
  static const String uploadsUnavailableMessage =
      'Uploads are unavailable right now, try again later.';

  final Dio _dio;
  final Dio _uploadDio;

  TailorStudioRemoteDatasource(
    this._dio, {
    Dio? uploadDio,
  }) : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 20),
                sendTimeout: const Duration(minutes: 3),
                receiveTimeout: const Duration(seconds: 30),
              ),
            );

  Future<TailorProfile?> getMyProfile() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(ApiPaths.tailorMe);
      return TailorStudioModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 404) return null;
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.tailorMe,
        data: TailorStudioModels.saveProfileToJson(input),
      );
      return TailorStudioModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PhotoUploadTicket> requestShowcasePhotoUpload(
    String contentType,
  ) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMePhotos,
        data: {'contentType': contentType},
      );
      return TailorStudioModels.photoUploadTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<void> deleteShowcasePhoto(String photoId) async {
    try {
      await _dio.delete<void>(ApiPaths.tailorMePhoto(photoId));
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<KycUploadTicket> requestKycDocumentUpload({
    required KycDocumentType type,
    required String contentType,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeKycDocuments,
        data: {
          'type': type.apiValue,
          'contentType': contentType,
        },
      );
      return TailorStudioModels.kycUploadTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<void> deleteKycDocument(String documentId) async {
    try {
      await _dio.delete<void>(ApiPaths.tailorMeKycDocument(documentId));
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<TailorProfile> submitKyc() async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeKycSubmit,
      );
      return TailorStudioModels.profileFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.tailorMeDesigns,
        queryParameters: {
          if (status != null) 'status': status.apiValue,
          'page': page,
          'pageSize': pageSize,
        },
      );
      return TailorStudioModels.designPageFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorDesign> getMyDesign(String designId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.tailorMeDesign(designId),
      );
      return TailorStudioModels.designFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorDesign> createDesign(SaveDesignInput input) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeDesigns,
        data: TailorStudioModels.saveDesignToJson(input),
      );
      return TailorStudioModels.designFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorDesign> updateDesign(
    String designId,
    SaveDesignInput input,
  ) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.tailorMeDesign(designId),
        data: TailorStudioModels.saveDesignToJson(input),
      );
      return TailorStudioModels.designFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> archiveDesign(String designId) async {
    try {
      await _dio.delete<void>(ApiPaths.tailorMeDesign(designId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PhotoUploadTicket> requestDesignPhotoUpload({
    required String designId,
    required String contentType,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeDesignPhotos(designId),
        data: {'contentType': contentType},
      );
      return TailorStudioModels.photoUploadTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  }) async {
    try {
      await _dio.delete<void>(ApiPaths.tailorMeDesignPhoto(designId, photoId));
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<VideoUploadTicket> requestDesignVideoUpload({
    required String designId,
    required String contentType,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeDesignVideo(designId),
        data: {'contentType': contentType},
      );
      return TailorStudioModels.videoUploadTicketFromJson(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<void> deleteDesignVideo(String designId) async {
    try {
      await _dio.delete<void>(ApiPaths.tailorMeDesignVideo(designId));
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<TailorDesign> publishDesign(String designId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeDesignPublish(designId),
      );
      return TailorStudioModels.designFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw _mapStorageError(e);
    }
  }

  Future<TailorDesign> unpublishDesign(String designId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.tailorMeDesignUnpublish(designId),
      );
      return TailorStudioModels.designFromJson(response.data ?? const {});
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

  AppFailure _mapStorageError(DioException error) {
    if (error.response?.statusCode == 503) {
      return const ServerFailure(uploadsUnavailableMessage, 503);
    }
    return DioErrorMapper.map(error);
  }
}
