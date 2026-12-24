import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/presentation/state/auth_controller.dart';
import '../storage/preferences_storage.dart';
import 'app_lock_controller.dart';
import 'biometric_login_store.dart';

final fingerprintReminderClockProvider =
    Provider<DateTime Function()>((ref) => () => DateTime.now().toUtc());

/// Whether to suggest turning on fingerprint unlock to the signed-in user.
///
/// It stays gentle: each "Not now" hides it for longer, the last one hides it
/// for good, and it never returns once fingerprint has been turned on, even if
/// the user later turns it off. The choice is kept per phone, like the
/// fingerprint setting itself.
class FingerprintReminderController extends AutoDisposeAsyncNotifier<bool> {
  static const String finishedKey = 'tf_fingerprint_reminder_finished';
  static const String dismissalsKey = 'tf_fingerprint_reminder_dismissals';
  static const String snoozedUntilKey = 'tf_fingerprint_reminder_snoozed_until';

  /// How long each "Not now" hides the reminder. One more hides it for good.
  static const List<Duration> snoozes = [Duration(days: 7), Duration(days: 30)];

  PreferencesStorage get _prefs => ref.read(preferencesStorageProvider);

  DateTime _now() => ref.read(fingerprintReminderClockProvider)();

  @override
  Future<bool> build() async {
    final (:canEnable, :enabled) = ref.watch(
      appLockControllerProvider.select(
        (lock) => (
          canEnable: lock.initialized && lock.biometricSupported,
          enabled: lock.biometricEnabled,
        ),
      ),
    );
    final role = ref.watch(
      authControllerProvider.select((auth) => auth.session?.role),
    );
    if (!canEnable || role == null) return false;

    if (enabled) {
      await _prefs.setBool(finishedKey, true);
      return false;
    }
    if (await _prefs.getBool(finishedKey) ?? false) return false;

    final snoozedUntil =
        DateTime.tryParse(await _prefs.getString(snoozedUntilKey) ?? '');
    if (snoozedUntil != null && _now().isBefore(snoozedUntil)) return false;

    // Someone who already signs in with a fingerprint doesn't need asking.
    final savedSignIn =
        await ref.read(biometricLoginStoreProvider).readForRole(role);
    return savedSignIn == null;
  }

  /// "Not now": hides the reminder, for longer each time.
  Future<void> dismiss() async {
    state = const AsyncData(false);
    final dismissals =
        int.tryParse(await _prefs.getString(dismissalsKey) ?? '') ?? 0;
    if (dismissals >= snoozes.length) {
      await _prefs.setBool(finishedKey, true);
      return;
    }
    await _prefs.setString(
      snoozedUntilKey,
      _now().add(snoozes[dismissals]).toIso8601String(),
    );
    await _prefs.setString(dismissalsKey, '${dismissals + 1}');
  }
}

final fingerprintReminderProvider =
    AsyncNotifierProvider.autoDispose<FingerprintReminderController, bool>(
  FingerprintReminderController.new,
);
