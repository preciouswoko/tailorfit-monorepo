import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/core/services/notification_preferences_provider.dart';
import 'package:tailorfit_mobile/core/services/notification_sound_service.dart';

void main() {
  setUp(() {
    SharedPreferences.setMockInitialValues(<String, Object>{});
  });

  test(
      'NativeNotificationSoundService plays once and debounces simultaneous FCM + SignalR alerts',
      () async {
    var now = DateTime.utc(2026, 12, 24, 22, 0, 0);
    var playCount = 0;

    final service = NativeNotificationSoundService(
      invokePlay: () async => playCount++,
      nowUtc: () => now,
      debounce: const Duration(seconds: 2),
    );

    await service.play();
    expect(playCount, 1);

    // Duplicate delivery 500ms later (e.g. FCM + SignalR) is debounced
    now = now.add(const Duration(milliseconds: 500));
    await service.play();
    expect(playCount, 1);

    // Next notification after debounce window plays again
    now = now.add(const Duration(seconds: 2));
    await service.play();
    expect(playCount, 2);
  });

  test('NativeNotificationSoundService stays silent when disabled by user',
      () async {
    var allowed = true;
    var playCount = 0;
    var now = DateTime.utc(2026, 12, 24, 22, 0, 0);

    final service = NativeNotificationSoundService(
      invokePlay: () async => playCount++,
      isAllowed: () => allowed,
      nowUtc: () => now,
    );

    allowed = false;
    await service.play();
    expect(playCount, 0);

    allowed = true;
    now = now.add(const Duration(seconds: 5));
    await service.play();
    expect(playCount, 1);
  });

  test(
      'NotificationPreferencesController toggles and persists notifications & sound',
      () async {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    expect(container.read(notificationPreferencesProvider).notificationsEnabled,
        isTrue);
    expect(container.read(notificationPreferencesProvider).soundEnabled, isTrue);
    expect(
        container.read(notificationPreferencesProvider).shouldPlaySound, isTrue);

    await container
        .read(notificationPreferencesProvider.notifier)
        .setSoundEnabled(false);
    expect(container.read(notificationPreferencesProvider).soundEnabled, isFalse);
    expect(container.read(notificationPreferencesProvider).shouldPlaySound,
        isFalse);

    await container
        .read(notificationPreferencesProvider.notifier)
        .setSoundEnabled(true);
    await container
        .read(notificationPreferencesProvider.notifier)
        .setNotificationsEnabled(false);
    expect(container.read(notificationPreferencesProvider).notificationsEnabled,
        isFalse);
    expect(container.read(notificationPreferencesProvider).shouldPlaySound,
        isFalse);

    // Persisted values survive app restart
    final prefs = await SharedPreferences.getInstance();
    expect(
      prefs.getBool(NotificationPreferencesController.notificationsEnabledKey),
      isFalse,
    );
    expect(
      prefs.getBool(NotificationPreferencesController.soundEnabledKey),
      isTrue,
    );
  });

  test('NativeNotificationSoundService swallows platform errors cleanly',
      () async {
    final service = NativeNotificationSoundService(
      invokePlay: () async => throw Exception('No channel'),
    );

    await expectLater(service.play(), completes);
  });
}
