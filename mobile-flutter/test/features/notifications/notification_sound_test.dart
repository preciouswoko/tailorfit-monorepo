import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/services/notification_sound_service.dart';

void main() {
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

  test('NativeNotificationSoundService swallows platform errors cleanly',
      () async {
    final service = NativeNotificationSoundService(
      invokePlay: () async => throw Exception('No channel'),
    );

    await expectLater(service.play(), completes);
  });
}
