import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/security/biometric_login_store.dart';
import 'package:tailorfit_mobile/core/storage/secure_storage.dart';
import 'package:tailorfit_mobile/core/storage/token_storage.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/security/domain/entities/security_entities.dart';
import 'package:tailorfit_mobile/features/security/domain/repositories/security_repository.dart';
import 'package:tailorfit_mobile/features/security/presentation/pages/devices_page.dart';
import 'package:tailorfit_mobile/features/security/presentation/pages/security_alerts_page.dart';
import 'package:tailorfit_mobile/features/security/presentation/state/security_provider.dart';

class _InMemorySecureStorage implements SecureStorage {
  final Map<String, String> _map = {'tf_access_token': 'tok'};

  @override
  Future<String?> read(String key) async => _map[key];

  @override
  Future<void> write(String key, String value) async => _map[key] = value;

  @override
  Future<void> delete(String key) async => _map.remove(key);
}

class _RecordingBiometricStore implements BiometricLoginStore {
  bool cleared = false;

  @override
  Future<void> clearAll() async => cleared = true;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeSecurityRepository implements SecurityRepository {
  String? removedDeviceId;
  bool signedOutEverywhere = false;

  @override
  Future<List<KnownDevice>> getDevices() async => [
        KnownDevice(
          id: 'this-device-id',
          label: 'Pixel 8',
          firstSeenAtUtc: DateTime.utc(2026, 12, 1),
          lastSeenAtUtc: DateTime.utc(2026, 12, 6),
          lastCountry: 'NG',
          isCurrent: true,
        ),
        KnownDevice(
          id: 'other-device-id',
          label: 'iPhone 15',
          firstSeenAtUtc: DateTime.utc(2026, 12, 2),
          lastSeenAtUtc: DateTime.utc(2026, 12, 5),
          lastCountry: 'GB',
          isCurrent: false,
        ),
      ];

  @override
  Future<void> removeDevice(String deviceId) async {
    removedDeviceId = deviceId;
  }

  @override
  Future<SecurityEventPage> getEvents(
          {int page = 1, int pageSize = 20}) async =>
      SecurityEventPage(
        items: [
          SecurityEvent(
            id: 'ev-1',
            userId: 'u-1',
            type: 'NewCountry',
            createdAtUtc: DateTime.utc(2026, 12, 6, 9, 30),
            country: 'GB',
            deviceLabel: 'iPhone 15',
          ),
        ],
        page: 1,
        pageSize: 20,
        total: 1,
      );

  @override
  Future<void> signOutEverywhere() async {
    signedOutEverywhere = true;
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('DevicesPage marks current device and signs out other device',
      (tester) async {
    final repo = _FakeSecurityRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          securityRepositoryProvider.overrideWithValue(repo),
        ],
        child: const MaterialApp(home: DevicesPage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('This device'), findsOneWidget);
    expect(find.text('Sign out device'), findsOneWidget);

    await tester.tap(find.text('Sign out device'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Sign Out'));
    await tester.pumpAndSettle();

    expect(repo.removedDeviceId, 'other-device-id');
  });

  testWidgets(
      'SecurityAlertsPage confirms "This wasn\'t me", calls sign-out-everywhere, and clears session',
      (tester) async {
    final repo = _FakeSecurityRepository();
    final secureStorage = _InMemorySecureStorage();
    final savedSignIns = _RecordingBiometricStore();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          securityRepositoryProvider.overrideWithValue(repo),
          tokenStorageProvider.overrideWithValue(TokenStorage(secureStorage)),
          biometricLoginStoreProvider.overrideWithValue(savedSignIns),
        ],
        child: const MaterialApp(home: SecurityAlertsPage()),
      ),
    );
    await tester.pumpAndSettle();

    final container = ProviderScope.containerOf(
      tester.element(find.byType(SecurityAlertsPage)),
    );

    expect(find.text('Unusual sign-in location'), findsOneWidget);

    await tester.tap(find.text("This wasn't me"));
    await tester.pumpAndSettle();
    expect(find.text('Sign Out Everywhere'), findsOneWidget);

    await tester.tap(find.text('Sign Out Everywhere'));
    await tester.pumpAndSettle();

    expect(repo.signedOutEverywhere, isTrue);
    expect(savedSignIns.cleared, isTrue);
    expect(
      container.read(authControllerProvider).status,
      AuthStatus.unauthenticated,
    );
  });
}
