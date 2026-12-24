import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../../core/utils/validators.dart';
import '../../../legal/domain/entities/legal_document.dart';
import '../../domain/entities/auth_session.dart';
import '../../domain/entities/user_role.dart';
import '../models/auth_models.dart';
import '../../../../shared/entities/gender.dart';

class AuthRemoteDatasource {
  final Dio _dio;

  const AuthRemoteDatasource(this._dio);

  Future<AuthSession> register({
    required String email,
    required String password,
    required String fullName,
    required UserRole role,
    required List<TermsReference> acceptedTerms,
    String? phoneNumber,
    Gender? gender,
  }) async {
    try {
      final body = <String, dynamic>{
        'email': email.trim(),
        'password': password,
        'fullName': fullName.trim(),
        'role': role.apiValue,
        'acceptedTerms': acceptedTerms.map((t) => t.toJson()).toList(),
        if (phoneNumber != null && phoneNumber.trim().isNotEmpty)
          'phoneNumber': Validators.normalizePhone(phoneNumber),
        if (gender != null) 'gender': gender.apiValue,
      };
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.authRegister,
        data: body,
      );
      return AuthModels.sessionFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<LoginOutcome> login({
    required String identifier,
    required String password,
  }) async {
    try {
      final trimmed = identifier.trim();
      final body = <String, dynamic>{
        'password': password,
        if (Validators.looksLikeEmail(trimmed))
          'email': trimmed
        else
          'phoneNumber': Validators.normalizeLoginPhone(trimmed),
      };
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.authLogin,
        data: body,
      );
      if (response.statusCode == 202) {
        return LoginVerificationRequired(
          AuthModels.challengeFromJson(response.data!),
        );
      }
      return LoginAuthenticated(AuthModels.sessionFromJson(response.data!));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<AuthSession> verifyLogin({
    required String challengeId,
    required String code,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.authLoginVerify,
        data: {'challengeId': challengeId, 'code': code.trim()},
      );
      return AuthModels.sessionFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<AuthSession> refreshSession(String refreshToken) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.authRefresh,
        data: {'refreshToken': refreshToken},
      );
      return AuthModels.sessionFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> logout(String refreshToken) async {
    try {
      await _dio.post<void>(
        ApiPaths.authLogout,
        data: {'refreshToken': refreshToken},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> requestPasswordReset(String email) async {
    try {
      await _dio.post<void>(
        ApiPaths.authPasswordResetRequest,
        data: {'email': email.trim()},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> confirmPasswordReset({
    required String token,
    required String newPassword,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.authPasswordResetConfirm,
        data: {'token': token.trim(), 'newPassword': newPassword},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
