import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/app_notification.dart';
import '../models/notification_models.dart';

class NotificationsRemoteDatasource {
  final Dio _dio;

  const NotificationsRemoteDatasource(this._dio);

  Future<List<AppNotification>> listMine() async {
    try {
      final response = await _dio.get<List<dynamic>>(ApiPaths.notificationsMe);
      return NotificationModels.listFromJson(
        response.data ?? const <dynamic>[],
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> markRead(String notificationId) async {
    try {
      await _dio.post<void>(ApiPaths.notificationRead(notificationId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<int> markAllRead() async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.notificationsReadAll,
      );
      return NotificationModels.markedFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
