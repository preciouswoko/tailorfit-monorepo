import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Abstraction for non-sensitive preferences (onboarding state, install device id).
abstract interface class PreferencesStorage {
  Future<bool?> getBool(String key);
  Future<void> setBool(String key, bool value);
  Future<String?> getString(String key);
  Future<void> setString(String key, String value);
}

class SharedPreferencesAdapter implements PreferencesStorage {
  const SharedPreferencesAdapter();

  Future<SharedPreferences> get _prefs => SharedPreferences.getInstance();

  @override
  Future<bool?> getBool(String key) async => (await _prefs).getBool(key);

  @override
  Future<void> setBool(String key, bool value) async =>
      (await _prefs).setBool(key, value);

  @override
  Future<String?> getString(String key) async => (await _prefs).getString(key);

  @override
  Future<void> setString(String key, String value) async =>
      (await _prefs).setString(key, value);
}

final preferencesStorageProvider = Provider<PreferencesStorage>((ref) {
  return const SharedPreferencesAdapter();
});
