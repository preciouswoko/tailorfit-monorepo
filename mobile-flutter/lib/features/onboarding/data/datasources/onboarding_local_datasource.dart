import '../../../../core/storage/preferences_storage.dart';

class OnboardingLocalDatasource {
  static const String _key = 'tf_onboarding_completed';
  final PreferencesStorage _prefs;

  const OnboardingLocalDatasource(this._prefs);

  Future<bool> readCompleted() async {
    return (await _prefs.getBool(_key)) ?? false;
  }

  Future<void> writeCompleted() => _prefs.setBool(_key, true);
}
