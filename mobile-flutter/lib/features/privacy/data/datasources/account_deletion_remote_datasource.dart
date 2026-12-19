import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/account_deletion.dart';
import '../models/account_deletion_models.dart';

class AccountDeletionRemoteDatasource {
  final Dio _dio;

  const AccountDeletionRemoteDatasource(this._dio);

  Future<AccountDeletionStatus> getStatus() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.accountDeletion);
      return AccountDeletionModels.statusFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<AccountDeletionStatus> request({
    required String password,
    required String confirmation,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.accountDeletion,
        data: {'password': password, 'confirmation': confirmation},
      );
      return AccountDeletionModels.statusFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> cancel() async {
    try {
      await _dio.delete<void>(ApiPaths.accountDeletion);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
