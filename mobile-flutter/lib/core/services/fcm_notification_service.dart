import 'dart:async';
import 'package:dio/dio.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import '../constants/api_paths.dart';

class FcmNotificationService {
  final FirebaseMessaging _messaging;
  final Dio _dio;
  StreamSubscription<RemoteMessage>? _openedSub;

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

  /// Registers handlers for push notifications tapped from background or
  /// terminated states, passing the notification title to [onNotificationTap].
  Future<void> listenForNotificationTaps(
    void Function(String? title) onNotificationTap,
  ) async {
    final initial = await _messaging.getInitialMessage();
    if (initial != null) {
      onNotificationTap(
          initial.notification?.title ?? initial.data['title']?.toString());
    }

    await _openedSub?.cancel();
    _openedSub = FirebaseMessaging.onMessageOpenedApp.listen((message) {
      onNotificationTap(
        message.notification?.title ?? message.data['title']?.toString(),
      );
    });
  }

  Future<void> dispose() async {
    await _openedSub?.cancel();
  }
}
