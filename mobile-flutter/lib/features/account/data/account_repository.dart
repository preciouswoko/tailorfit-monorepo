import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../core/constants/api_paths.dart';
import '../../../core/errors/app_failure.dart';
import '../../../core/network/dio_error_mapper.dart';
import '../../../core/storage/token_storage.dart';
import '../../../shared/entities/gender.dart';
import '../domain/entities/user_profile.dart';

abstract interface class AccountRepository {
  Future<UserProfile> getMyProfile();

  Future<UserProfile> updateMyProfile({
    String? fullName,
    String? phoneNumber,
    Gender? gender,
  });

  Future<UserProfile> uploadProfilePhoto({
    required Uint8List bytes,
    required String contentType,
  });

  Future<UserProfile> removeProfilePhoto();

  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  });
}

class AccountRepositoryImpl implements AccountRepository {
  static const Set<String> allowedPhotoTypes = {
    'image/jpeg',
    'image/png',
    'image/webp',
  };

  final Dio _dio;
  final Dio _uploadDio;
  final TokenStorage _tokenStorage;

  AccountRepositoryImpl(
    this._dio, {
    required TokenStorage tokenStorage,
    Dio? uploadDio,
  })  : _tokenStorage = tokenStorage,
        _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 30),
                sendTimeout: const Duration(seconds: 60),
                receiveTimeout: const Duration(seconds: 30),
              ),
            );

  @override
  Future<UserProfile> getMyProfile() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.userMe);
      return UserProfile.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<UserProfile> updateMyProfile({
    String? fullName,
    String? phoneNumber,
    Gender? gender,
  }) async {
    try {
      final response = await _dio.patch<Map<String, dynamic>>(
        ApiPaths.userMe,
        data: <String, dynamic>{
          if (fullName != null) 'fullName': fullName.trim(),
          if (phoneNumber != null) 'phoneNumber': phoneNumber.trim(),
          if (gender != null) 'gender': gender.apiValue,
        },
      );
      return UserProfile.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<UserProfile> uploadProfilePhoto({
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

    late final ProfilePhotoUploadTicket ticket;
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.userMePhoto,
        data: {'contentType': normalized},
      );
      ticket = ProfilePhotoUploadTicket.fromJson(response.data ?? const {});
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
        ticket.uploadUrl,
        data: Stream.fromIterable([bytes]),
        options: Options(
          contentType: normalized,
          headers: {Headers.contentLengthHeader: bytes.length},
        ),
      );
    } on DioException catch (e) {
      // The account already points at the photo that never arrived.
      try {
        await removeProfilePhoto();
      } catch (_) {
        // The avatar falls back to initials, so the upload error matters more.
      }
      throw DioErrorMapper.mapUpload(e);
    }

    return getMyProfile();
  }

  @override
  Future<UserProfile> removeProfilePhoto() async {
    try {
      final response =
          await _dio.delete<Map<String, dynamic>>(ApiPaths.userMePhoto);
      return UserProfile.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.userMePassword,
        data: {
          'currentPassword': currentPassword,
          'newPassword': newPassword,
        },
      );
      final data = response.data;
      if (data != null &&
          data['token'] is String &&
          data['refreshToken'] is String &&
          data['accessTokenExpiresAtUtc'] is String) {
        await _tokenStorage.save(
          StoredTokens(
            accessToken: data['token'] as String,
            refreshToken: data['refreshToken'] as String,
            accessTokenExpiresAtUtc:
                DateTime.parse(data['accessTokenExpiresAtUtc'] as String)
                    .toUtc(),
          ),
        );
      }
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
