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

  Stream<String> get onTokenRefresh => _messaging.onTokenRefresh;

  Stream<RemoteMessage> get onForegroundMessage => FirebaseMessaging.onMessage;

  Future<String?> initForRole({
    required String role,
    required String platform,
    bool soundEnabled = true,
  }) async {
    await _messaging.requestPermission(alert: true, badge: true, sound: true);
    await setForegroundPresentation(
      alert: true,
      badge: true,
      sound: soundEnabled,
    );
    await _messaging.subscribeToTopic('tailorfit_all');
    await _messaging.subscribeToTopic('tailorfit_${role.toLowerCase()}');
    final token = await _messaging.getToken();

    if (token != null && token.isNotEmpty) {
      await registerToken(token: token, platform: platform);
    }
    return token;
  }

  Future<void> setForegroundPresentation({
    required bool alert,
    required bool badge,
    required bool sound,
  }) async {
    await _messaging.setForegroundNotificationPresentationOptions(
      alert: alert,
      badge: badge,
      sound: sound,
    );
  }

  Future<void> registerToken({
    required String token,
    required String platform,
  }) async {
    if (token.isEmpty) return;
    await _dio.post<void>(
      ApiPaths.authDeviceToken,
      data: {'fcmToken': token, 'platform': platform},
    );
  }

  Future<void> unsubscribeRole({required String role}) async {
    await _messaging.unsubscribeFromTopic('tailorfit_${role.toLowerCase()}');
    await _messaging.unsubscribeFromTopic('tailorfit_all');
  }
}
