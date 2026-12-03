import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';

class FcmNotificationService {
  final FirebaseMessaging _messaging = FirebaseMessaging.instance;

  Future<String?> initForRole({
    required String role,
    required String apiBaseUrl,
    required String jwtToken,
    required String platform,
  }) async {
    await _messaging.requestPermission(alert: true, badge: true, sound: true);
    await _messaging.subscribeToTopic('tailorfit_all');
    await _messaging.subscribeToTopic('tailorfit_${role.toLowerCase()}');
    final token = await _messaging.getToken();

    if (token != null) {
      await Dio().post(
        '$apiBaseUrl/api/auth/device-token',
        data: {'fcmToken': token, 'platform': platform},
        options: Options(headers: {'Authorization': 'Bearer $jwtToken'}),
      );
    }
    return token;
  }
}
