import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../storage/preferences_storage.dart';

class NotificationPreferences {
  final bool notificationsEnabled;
  final bool soundEnabled;

  const NotificationPreferences({
    this.notificationsEnabled = true,
    this.soundEnabled = true,
  });

  bool get shouldPlaySound => notificationsEnabled && soundEnabled;

  NotificationPreferences copyWith({
    bool? notificationsEnabled,
    bool? soundEnabled,
  }) {
    return NotificationPreferences(
      notificationsEnabled: notificationsEnabled ?? this.notificationsEnabled,
      soundEnabled: soundEnabled ?? this.soundEnabled,
    );
  }
}

class NotificationPreferencesController
    extends StateNotifier<NotificationPreferences> {
  static const String notificationsEnabledKey = 'tf_notifications_enabled';
  static const String soundEnabledKey = 'tf_notification_sound_enabled';

  final PreferencesStorage _prefs;

  NotificationPreferencesController(this._prefs)
      : super(const NotificationPreferences()) {
    unawaited(_load());
  }

  Future<void> _load() async {
    try {
      final enabled = await _prefs.getBool(notificationsEnabledKey);
      final sound = await _prefs.getBool(soundEnabledKey);
      if (!mounted) return;
      state = NotificationPreferences(
        notificationsEnabled: enabled ?? true,
        soundEnabled: sound ?? true,
      );
    } catch (_) {
      // Keep safe defaults when storage is unavailable in tests.
    }
  }

  Future<void> setNotificationsEnabled(bool enabled) async {
    state = state.copyWith(notificationsEnabled: enabled);
    try {
      await _prefs.setBool(notificationsEnabledKey, enabled);
    } catch (_) {}
  }

  Future<void> setSoundEnabled(bool enabled) async {
    state = state.copyWith(soundEnabled: enabled);
    try {
      await _prefs.setBool(soundEnabledKey, enabled);
    } catch (_) {}
  }
}

final notificationPreferencesProvider = StateNotifierProvider<
    NotificationPreferencesController, NotificationPreferences>((ref) {
  return NotificationPreferencesController(
    ref.watch(preferencesStorageProvider),
  );
});
