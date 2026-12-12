import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/network/auth_interceptor.dart';
import 'package:tailorfit_mobile/core/network/dio_error_mapper.dart';
import 'package:tailorfit_mobile/core/network/token_refresher.dart';
import 'package:tailorfit_mobile/core/storage/device_id_provider.dart';
import 'package:tailorfit_mobile/core/storage/preferences_storage.dart';
import 'package:tailorfit_mobile/core/storage/secure_storage.dart';
import 'package:tailorfit_mobile/core/storage/token_storage.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/rider/data/datasources/rider_remote_datasource.dart';
import 'package:tailorfit_mobile/features/rider/data/repositories/rider_repository_impl.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';

class _InMemorySecureStorage implements SecureStorage {
  final Map<String, String> _values = {};

  @override
  Future<void> delete(String key) async => _values.remove(key);

  @override
  Future<String?> read(String key) async => _values[key];

  @override
  Future<void> write(String key, String value) async => _values[key] = value;
}

class _SlowPrefsStorage implements PreferencesStorage {
  String? _stored;
  int writes = 0;

  @override
  Future<bool?> getBool(String key) async => null;

  @override
  Future<String?> getString(String key) async {
    await Future<void>.delayed(const Duration(milliseconds: 10));
    return _stored;
  }

  @override
  Future<void> setBool(String key, bool value) async {}

  @override
  Future<void> setString(String key, String value) async {
    writes++;
    _stored = value;
  }
}

class _FakeRiderRemote extends RiderRemoteDatasource {
  _FakeRiderRemote() : super(Dio());

  final List<String> deletedIds = [];

  @override
  Future<RiderDocumentUploadTicket> requestDocumentUpload({
    required RiderDocumentType type,
    required String contentType,
  }) async {
    return RiderDocumentUploadTicket(
      documentId: 'doc-orphan-1',
      type: type,
      uploadUrl: 'https://upload.test/doc',
    );
  }

  @override
  Future<void> uploadPresignedBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    throw const NetworkFailure('upload dropped');
  }

  @override
  Future<void> deleteDocument(String documentId) async {
    deletedIds.add(documentId);
  }
}

void main() {
  group('TokenRefresher', () {
    test('skips redundant refresh when a newer unexpired access token is stored',
        () async {
      final storage = TokenStorage(_InMemorySecureStorage());
      await storage.save(
        StoredTokens(
          accessToken: 'token-v2',
          refreshToken: 'refresh-v2',
          accessTokenExpiresAtUtc:
              DateTime.now().toUtc().add(const Duration(minutes: 10)),
        ),
      );

      var refreshCalls = 0;
      final refresher = TokenRefresher(
        tokenStorage: storage,
        onRefresh: (_) async {
          refreshCalls++;
          return const TokenRefreshRejected();
        },
      );

      final result = await refresher.refresh(rejectedAccessToken: 'token-v1');
      expect(result, isA<TokenRefreshSucceeded>());
      expect((result as TokenRefreshSucceeded).tokens.accessToken, 'token-v2');
      expect(refreshCalls, 0);
    });

    test('getFreshAccessToken refreshes expired access token single-flight',
        () async {
      final storage = TokenStorage(_InMemorySecureStorage());
      await storage.save(
        StoredTokens(
          accessToken: 'expired-token',
          refreshToken: 'refresh-1',
          accessTokenExpiresAtUtc:
              DateTime.now().toUtc().subtract(const Duration(minutes: 1)),
        ),
      );

      var refreshCalls = 0;
      final refresher = TokenRefresher(
        tokenStorage: storage,
        onRefresh: (rt) async {
          refreshCalls++;
          await Future<void>.delayed(const Duration(milliseconds: 10));
          return TokenRefreshSucceeded(
            StoredTokens(
              accessToken: 'fresh-token',
              refreshToken: 'refresh-2',
              accessTokenExpiresAtUtc:
                  DateTime.now().toUtc().add(const Duration(minutes: 15)),
            ),
          );
        },
      );

      final results = await Future.wait([
        refresher.getFreshAccessToken(),
        refresher.getFreshAccessToken(),
      ]);
      expect(results, ['fresh-token', 'fresh-token']);
      expect(refreshCalls, 1);
    });
  });

  group('DeviceIdStore', () {
    test('serializes concurrent first-launch getOrCreate calls', () async {
      final prefs = _SlowPrefsStorage();
      final store = DeviceIdStore(prefs);
      final ids = await Future.wait([store.getOrCreate(), store.getOrCreate()]);
      expect(ids[0], ids[1]);
      expect(prefs.writes, 1);
    });
  });

  group('DioErrorMapper', () {
    test('maps HTTP 402 to PaymentRequiredFailure', () {
      final err = DioException(
        requestOptions: RequestOptions(path: '/api/scans'),
        response: Response<Map<String, dynamic>>(
          requestOptions: RequestOptions(path: '/api/scans'),
          statusCode: 402,
          data: {'error': 'Monthly free scan quota reached.'},
        ),
        type: DioExceptionType.badResponse,
      );
      final mapped = DioErrorMapper.map(err);
      expect(mapped, isA<PaymentRequiredFailure>());
      expect(mapped.statusCode, 402);
      expect(mapped.message, 'Monthly free scan quota reached.');
    });
  });

  group('SharedPreferencesLastAddressesStore', () {
    test('isolates saved addresses per userId and drops legacy global key',
        () async {
      SharedPreferences.setMockInitialValues({
        'tailorfit.checkout.last_addresses.v1': '{"sameAsDelivery":true}',
      });

      const storeA = SharedPreferencesLastAddressesStore(userId: 'user-a');
      const storeB = SharedPreferencesLastAddressesStore(userId: 'user-b');

      await storeA.save(
        const SavedCheckoutAddresses(
          deliveryAddress: OrderAddress(
            line: '12 Adeola Odeku',
            city: 'Lagos',
            countryCode: 'NG',
            phoneNumber: '+2348011111111',
          ),
        ),
      );

      final loadedA = await storeA.load();
      final loadedB = await storeB.load();
      expect(loadedA.deliveryAddress?.line, '12 Adeola Odeku');
      expect(loadedB.deliveryAddress, isNull);

      final prefs = await SharedPreferences.getInstance();
      expect(prefs.containsKey('tailorfit.checkout.last_addresses.v1'), isFalse);
    });
  });

  group('RiderRepositoryImpl', () {
    test('deletes orphaned document record if presigned upload fails',
        () async {
      final remote = _FakeRiderRemote();
      final repo = RiderRepositoryImpl(remote);

      await expectLater(
        repo.uploadDocument(
          type: RiderDocumentType.licencePhoto,
          bytes: Uint8List.fromList([1, 2, 3]),
          contentType: 'image/jpeg',
        ),
        throwsA(isA<NetworkFailure>()),
      );
      expect(remote.deletedIds, ['doc-orphan-1']);
    });
  });
}
