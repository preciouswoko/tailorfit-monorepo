import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/privacy_consent.dart';
import '../models/privacy_models.dart';

class PrivacyRemoteDatasource {
  final Dio _dio;

  const PrivacyRemoteDatasource(this._dio);

  Future<List<PrivacyConsent>> getConsents() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.userMe);
      return PrivacyModels.consentsFromProfile(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> withdrawConsent(String purpose) async {
    try {
      await _dio.delete<void>(ApiPaths.userConsent(purpose));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
