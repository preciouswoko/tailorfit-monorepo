import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Plays the device's default notification chime for foreground/in-app alerts
/// (SignalR live notifications and foreground FCM messages). Background/locked
/// push sounds are handled directly by the OS via the `tailorfit_alerts`
/// notification channel and APNs `sound: "default"`.
abstract interface class NotificationSoundService {
  Future<void> play();
}

class NativeNotificationSoundService implements NotificationSoundService {
  static const MethodChannel _channel =
      MethodChannel('tailorfit/notification_sound');
  static const Duration defaultDebounce = Duration(seconds: 2);

  final Future<void> Function() _invokePlay;
  final DateTime Function() _nowUtc;
  final Duration _debounce;
  DateTime? _lastPlayedAtUtc;

  NativeNotificationSoundService({
    Future<void> Function()? invokePlay,
    DateTime Function()? nowUtc,
    Duration debounce = defaultDebounce,
  })  : _invokePlay = invokePlay ?? _defaultInvokePlay,
        _nowUtc = nowUtc ?? (() => DateTime.now().toUtc()),
        _debounce = debounce;

  static Future<void> _defaultInvokePlay() async {
    if (kIsWeb) return;
    try {
      await _channel.invokeMethod<void>('play');
    } catch (_) {
      // Missing plugin/channel in widget tests or unsupported platforms must
      // never interrupt notification handling.
    }
  }

  @override
  Future<void> play() async {
    final now = _nowUtc();
    final last = _lastPlayedAtUtc;
    if (last != null && now.difference(last) < _debounce) {
      return;
    }
    _lastPlayedAtUtc = now;
    try {
      await _invokePlay();
    } catch (_) {
      // Never fail notification delivery if sound playback fails.
    }
  }
}

final notificationSoundServiceProvider = Provider<NotificationSoundService>(
  (ref) => NativeNotificationSoundService(),
);
