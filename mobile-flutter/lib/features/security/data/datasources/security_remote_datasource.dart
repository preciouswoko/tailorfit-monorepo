import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/security_entities.dart';
import '../models/security_models.dart';

class SecurityRemoteDatasource {
  final Dio _dio;

  const SecurityRemoteDatasource(this._dio);

  Future<List<KnownDevice>> getDevices() async {
    try {
      final response = await _dio.get<List<dynamic>>(ApiPaths.securityDevices);
      final data = response.data ?? const <dynamic>[];
      return data
          .map((e) => SecurityModels.deviceFromJson(e as Map<String, dynamic>))
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> removeDevice(String deviceId) async {
    try {
      await _dio.delete<void>(ApiPaths.securityDevice(deviceId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<SecurityEventPage> getEvents({int page = 1, int pageSize = 20}) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.securityEvents,
        queryParameters: {'page': page, 'pageSize': pageSize},
      );
      return SecurityModels.eventPageFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> signOutEverywhere() async {
    try {
      await _dio.post<void>(ApiPaths.securitySignOutEverywhere);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
