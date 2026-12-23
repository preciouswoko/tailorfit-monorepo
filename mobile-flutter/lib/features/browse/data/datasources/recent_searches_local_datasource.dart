import 'dart:convert';

import '../../../../core/storage/preferences_storage.dart';

/// Keeps recent searches on this phone, separately for each account.
class RecentSearchesLocalDatasource {
  static const String _keyPrefix = 'tailorfit.market.recent_searches.v1.';

  final PreferencesStorage _preferences;

  const RecentSearchesLocalDatasource(this._preferences);

  Future<List<String>> read(String userId) async {
    final raw = await _preferences.getString('$_keyPrefix$userId');
    if (raw == null || raw.isEmpty) return const [];
    return (jsonDecode(raw) as List<dynamic>).cast<String>().toList();
  }

  Future<void> write(String userId, List<String> searches) {
    return _preferences.setString('$_keyPrefix$userId', jsonEncode(searches));
  }
}
