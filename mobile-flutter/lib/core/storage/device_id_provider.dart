import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'preferences_storage.dart';

/// Generates and caches an install-scoped `X-TailorFit-Device-Id`
/// (8-64 chars of letters, digits, '-' or '_') per `contracts/openapi.yaml`.
class DeviceIdStore {
  static const String _key = 'tf_device_id';
  static const String _alphabet =
      'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_';

  final PreferencesStorage _prefs;
  String? _cached;

  DeviceIdStore(this._prefs);

  Future<String> getOrCreate() async {
    if (_cached != null) return _cached!;
    final existing = await _prefs.getString(_key);
    if (existing != null && existing.length >= 8) {
      _cached = existing;
      return existing;
    }
    final generated = _generateId(32);
    await _prefs.setString(_key, generated);
    _cached = generated;
    return generated;
  }

  static String _generateId(int length) {
    final rng = Random.secure();
    return List.generate(
      length,
      (_) => _alphabet[rng.nextInt(_alphabet.length)],
    ).join();
  }
}

final deviceIdStoreProvider = Provider<DeviceIdStore>((ref) {
  return DeviceIdStore(ref.watch(preferencesStorageProvider));
});
