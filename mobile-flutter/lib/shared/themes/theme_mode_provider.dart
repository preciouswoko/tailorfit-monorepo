import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Persists Light (Bright) vs Dark mode selection across restarts.
class ThemeModeController extends StateNotifier<ThemeMode> {
  static const String _prefKey = 'tf_theme_mode';

  final Future<SharedPreferences> Function() _prefsLoader;
  bool _loaded = false;

  ThemeModeController({Future<SharedPreferences> Function()? prefsLoader})
      : _prefsLoader = prefsLoader ?? SharedPreferences.getInstance,
        super(ThemeMode.light);

  Future<void> load() async {
    if (_loaded) return;
    _loaded = true;
    try {
      final prefs = await _prefsLoader();
      final saved = prefs.getString(_prefKey);
      if (!mounted) return;
      if (saved == 'dark') {
        state = ThemeMode.dark;
      } else if (saved == 'light') {
        state = ThemeMode.light;
      }
    } catch (_) {
      // Keep default light mode if preferences are unavailable.
    }
  }

  Future<void> setDarkMode(bool dark) async {
    final next = dark ? ThemeMode.dark : ThemeMode.light;
    state = next;
    try {
      final prefs = await _prefsLoader();
      await prefs.setString(_prefKey, dark ? 'dark' : 'light');
    } catch (_) {
      // Best-effort persistence.
    }
  }

  Future<void> toggle() => setDarkMode(state != ThemeMode.dark);
}

final themeModeProvider =
    StateNotifierProvider<ThemeModeController, ThemeMode>((ref) {
  return ThemeModeController();
});
