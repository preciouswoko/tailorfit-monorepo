import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../constants/api_paths.dart';
import '../network/api_client.dart';

final fcmNotificationServiceProvider = Provider<FcmNotificationService>(
  (ref) => FcmNotificationService(dio: ref.watch(apiClientProvider)),
);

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
    for (final topic in _topics(role, soundEnabled)) {
      await _messaging.subscribeToTopic(topic);
    }
    final token = await _messaging.getToken();

    if (token != null && token.isNotEmpty) {
      await registerToken(
        token: token,
        platform: platform,
        soundEnabled: soundEnabled,
      );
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
    required bool soundEnabled,
  }) async {
    if (token.isEmpty) return;
    await _dio.post<void>(
      ApiPaths.authDeviceToken,
      data: {
        'fcmToken': token,
        'platform': platform,
        'soundEnabled': soundEnabled,
      },
    );
  }

  Future<void> unsubscribeRole({
    required String role,
    required bool soundEnabled,
  }) async {
    for (final topic in _topics(role, soundEnabled)) {
      await _messaging.unsubscribeFromTopic(topic);
    }
  }

  /// Deletes this phone's push token: Firebase then refuses every push to it and
  /// drops its topics. Throws when Firebase can't be reached.
  Future<void> stopReceiving() async {
    await _messaging.deleteToken().timeout(const Duration(seconds: 20));
    await setForegroundPresentation(alert: false, badge: false, sound: false);
  }

  /// Broadcast topics; the API sends each broadcast to a silent twin as well.
  static List<String> _topics(String role, bool soundEnabled) {
    final suffix = soundEnabled ? '' : '_silent';
    return ['tailorfit_all$suffix', 'tailorfit_${role.toLowerCase()}$suffix'];
  }
}
