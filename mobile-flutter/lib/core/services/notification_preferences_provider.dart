import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../storage/preferences_storage.dart';

class NotificationPreferences {
  final bool notificationsEnabled;
  final bool soundEnabled;

  /// False until the saved choices have been read. Nothing may register for
  /// push before then, or a phone with push off would be registered again.
  final bool isLoaded;

  const NotificationPreferences({
    this.notificationsEnabled = true,
    this.soundEnabled = true,
    this.isLoaded = false,
  });

  bool get shouldPlaySound => notificationsEnabled && soundEnabled;

  NotificationPreferences copyWith({
    bool? notificationsEnabled,
    bool? soundEnabled,
  }) {
    return NotificationPreferences(
      notificationsEnabled: notificationsEnabled ?? this.notificationsEnabled,
      soundEnabled: soundEnabled ?? this.soundEnabled,
      isLoaded: isLoaded,
    );
  }
}

class NotificationPreferencesController
    extends StateNotifier<NotificationPreferences> {
  static const String notificationsEnabledKey = 'tf_notifications_enabled';
  static const String soundEnabledKey = 'tf_notification_sound_enabled';

  final PreferencesStorage _prefs;
  late final Future<void> _loaded;

  NotificationPreferencesController(this._prefs)
      : super(const NotificationPreferences()) {
    _loaded = _load();
  }

  Future<void> _load() async {
    try {
      final enabled = await _prefs.getBool(notificationsEnabledKey);
      final sound = await _prefs.getBool(soundEnabledKey);
      if (!mounted) return;
      state = NotificationPreferences(
        notificationsEnabled: enabled ?? true,
        soundEnabled: sound ?? true,
        isLoaded: true,
      );
    } catch (_) {
      if (mounted) state = const NotificationPreferences(isLoaded: true);
    }
  }

  Future<void> setNotificationsEnabled(bool enabled) async {
    await _loaded;
    if (!mounted) return;
    state = state.copyWith(notificationsEnabled: enabled);
    try {
      await _prefs.setBool(notificationsEnabledKey, enabled);
    } catch (_) {}
  }

  Future<void> setSoundEnabled(bool enabled) async {
    await _loaded;
    if (!mounted) return;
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
