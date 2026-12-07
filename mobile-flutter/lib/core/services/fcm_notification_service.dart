import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import '../constants/api_paths.dart';

class FcmNotificationService {
  final FirebaseMessaging _messaging;
  final Dio _dio;

  FcmNotificationService({
    required Dio dio,
    FirebaseMessaging? messaging,
  })  : _dio = dio,
        _messaging = messaging ?? FirebaseMessaging.instance;

  Future<String?> initForRole({
    required String role,
    required String platform,
  }) async {
    await _messaging.requestPermission(alert: true, badge: true, sound: true);
    await _messaging.subscribeToTopic('tailorfit_all');
    await _messaging.subscribeToTopic('tailorfit_${role.toLowerCase()}');
    final token = await _messaging.getToken();

    if (token != null) {
      await _dio.post<void>(
        ApiPaths.authDeviceToken,
        data: {'fcmToken': token, 'platform': platform},
      );
    }
    return token;
  }
}
