import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/constants/api_paths.dart';
import 'package:tailorfit_mobile/core/network/auth_interceptor.dart';
import 'package:tailorfit_mobile/core/storage/device_id_provider.dart';
import 'package:tailorfit_mobile/core/storage/preferences_storage.dart';
import 'package:tailorfit_mobile/core/storage/secure_storage.dart';
import 'package:tailorfit_mobile/core/storage/token_storage.dart';
import 'package:tailorfit_mobile/features/auth/data/datasources/auth_remote_datasource.dart';
import 'package:tailorfit_mobile/features/auth/data/repositories/auth_repository_impl.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';

class _InMemorySecureStorage implements SecureStorage {
  final Map<String, String> _store = {};

  @override
  Future<String?> read(String key) async => _store[key];

  @override
  Future<void> write(String key, String value) async => _store[key] = value;

  @override
  Future<void> delete(String key) async => _store.remove(key);
}

class _InMemoryPrefs implements PreferencesStorage {
  final Map<String, Object> _store = {};

  @override
  Future<bool?> getBool(String key) async => _store[key] as bool?;

  @override
  Future<void> setBool(String key, bool value) async => _store[key] = value;

  @override
  Future<String?> getString(String key) async => _store[key] as String?;

  @override
  Future<void> setString(String key, String value) async => _store[key] = value;
}

typedef _FetchHandler = Future<ResponseBody> Function(RequestOptions options);

class _FakeAdapter implements HttpClientAdapter {
  final _FetchHandler handler;
  _FakeAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) =>
      handler(options);

  @override
  void close({bool force = false}) {}
}

ResponseBody _jsonResponse(int statusCode, Map<String, dynamic> body) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

String _jwtWithRole(String role) {
  final header = base64Url.encode(utf8.encode(jsonEncode({'alg': 'HS256'})));
  final payload = base64Url.encode(utf8.encode(jsonEncode({
    'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier':
        'user-1',
    'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress':
        'a@b.com',
    'http://schemas.microsoft.com/ws/2008/06/identity/claims/role': role,
  })));
  return '${header.replaceAll('=', '')}.${payload.replaceAll('=', '')}.sig';
}

void main() {
  group('AuthInterceptor', () {
    late TokenStorage tokenStorage;
    late DeviceIdStore deviceIdStore;

    setUp(() async {
      tokenStorage = TokenStorage(_InMemorySecureStorage());
      deviceIdStore = DeviceIdStore(_InMemoryPrefs());
      await tokenStorage.save(
        StoredTokens(
          accessToken: 'old-access',
          refreshToken: 'refresh-1',
          accessTokenExpiresAtUtc:
              DateTime.now().toUtc().add(const Duration(minutes: 10)),
        ),
      );
    });

    test(
        'refreshes once on concurrent 401 responses and retries with new token',
        () async {
      var refreshCalls = 0;
      var protectedCalls = 0;
      String? capturedDeviceId;

      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        capturedDeviceId = options.headers['X-TailorFit-Device-Id'] as String?;
        protectedCalls++;
        if (options.headers['Authorization'] == 'Bearer old-access') {
          return _jsonResponse(401, {'error': 'Token expired'});
        }
        return _jsonResponse(200, {'ok': true});
      });

      dio.interceptors.add(
        AuthInterceptor(
          dio: dio,
          tokenStorage: tokenStorage,
          deviceIdStore: deviceIdStore,
          onRefresh: (refreshToken) async {
            refreshCalls++;
            expect(refreshToken, 'refresh-1');
            await Future<void>.delayed(const Duration(milliseconds: 20));
            return TokenRefreshSucceeded(
              StoredTokens(
                accessToken: 'new-access',
                refreshToken: 'refresh-2',
                accessTokenExpiresAtUtc:
                    DateTime.now().toUtc().add(const Duration(minutes: 15)),
              ),
            );
          },
          onSessionExpired: () async {},
          onTermsRequired: () {},
        ),
      );

      final responses = await Future.wait([
        dio.get<Map<String, dynamic>>('/api/orders'),
        dio.get<Map<String, dynamic>>('/api/orders'),
      ]);

      expect(refreshCalls, 1);
      expect(protectedCalls, 4);
      expect(capturedDeviceId, isNotNull);
      expect(capturedDeviceId!.length, greaterThanOrEqualTo(16));
      expect(responses[0].data?['ok'], isTrue);
      expect(responses[1].data?['ok'], isTrue);
      expect((await tokenStorage.read())?.accessToken, 'new-access');
    });

    test('clears tokens and triggers onSessionExpired when refresh is rejected',
        () async {
      var expiredCount = 0;
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((_) async {
        return _jsonResponse(401, {'error': 'Unauthorized'});
      });

      dio.interceptors.add(
        AuthInterceptor(
          dio: dio,
          tokenStorage: tokenStorage,
          deviceIdStore: deviceIdStore,
          onRefresh: (_) async => const TokenRefreshRejected(),
          onSessionExpired: () async => expiredCount++,
          onTermsRequired: () {},
        ),
      );

      await expectLater(
        () => dio.get<Map<String, dynamic>>('/api/orders'),
        throwsA(isA<DioException>()),
      );
      expect(expiredCount, 1);
      expect(await tokenStorage.read(), isNull);
    });

    test('preserves tokens and passes error through when refresh returns 503',
        () async {
      var expiredCount = 0;
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((_) async {
        return _jsonResponse(401, {'error': 'Unauthorized'});
      });

      final refreshDio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      refreshDio.httpClientAdapter = _FakeAdapter((options) async {
        expect(options.path, ApiPaths.authRefresh);
        return _jsonResponse(503, {'error': 'Service unavailable'});
      });

      dio.interceptors.add(
        AuthInterceptor(
          dio: dio,
          tokenStorage: tokenStorage,
          deviceIdStore: deviceIdStore,
          onRefresh: (refreshToken) async {
            await refreshDio.post<Map<String, dynamic>>(
              ApiPaths.authRefresh,
              data: {'refreshToken': refreshToken},
            );
            return const TokenRefreshTransientFailure();
          },
          onSessionExpired: () async => expiredCount++,
          onTermsRequired: () {},
        ),
      );

      await expectLater(
        () => dio.get<Map<String, dynamic>>('/api/orders'),
        throwsA(
          isA<DioException>().having(
            (e) => e.type,
            'type',
            DioExceptionType.connectionError,
          ),
        ),
      );
      expect(expiredCount, 0);
      expect((await tokenStorage.read())?.refreshToken, 'refresh-1');
    });

    test('triggers onTermsRequired when server answers HTTP 428', () async {
      var termsTriggered = 0;
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((_) async {
        return _jsonResponse(428, {
          'error': 'Accept updated terms',
          'code': 'terms_acceptance_required',
          'pending': [],
        });
      });

      dio.interceptors.add(
        AuthInterceptor(
          dio: dio,
          tokenStorage: tokenStorage,
          deviceIdStore: deviceIdStore,
          onRefresh: (_) async => const TokenRefreshRejected(),
          onSessionExpired: () async {},
          onTermsRequired: () => termsTriggered++,
        ),
      );

      await expectLater(
        () => dio.get<Map<String, dynamic>>('/api/orders'),
        throwsA(isA<DioException>()),
      );
      expect(termsTriggered, 1);
    });
  });

  group('AuthRepositoryImpl.restoreSession', () {
    test('refreshes expired stored tokens on restart and extracts JWT role',
        () async {
      final tokenStorage = TokenStorage(_InMemorySecureStorage());
      await tokenStorage.save(
        StoredTokens(
          accessToken: _jwtWithRole('Tailor'),
          refreshToken: 'stored-refresh',
          accessTokenExpiresAtUtc:
              DateTime.now().toUtc().subtract(const Duration(minutes: 5)),
        ),
      );

      final freshJwt = _jwtWithRole('Tailor');
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        expect(options.path, ApiPaths.authRefresh);
        return _jsonResponse(200, {
          'token': freshJwt,
          'userId': 'user-1',
          'email': 'a@b.com',
          'role': 'Tailor',
          'refreshToken': 'rotated-refresh',
          'accessTokenExpiresAtUtc': DateTime.now()
              .toUtc()
              .add(const Duration(minutes: 15))
              .toIso8601String(),
        });
      });

      final repo = AuthRepositoryImpl(
        remote: AuthRemoteDatasource(dio),
        tokenStorage: tokenStorage,
      );

      final restored = await repo.restoreSession();
      expect(restored, isNotNull);
      expect(restored!.role, UserRole.tailor);
      expect((await tokenStorage.read())?.refreshToken, 'rotated-refresh');
    });

    test(
        'preserves stored tokens and restores session from claims when offline with expired access token',
        () async {
      final tokenStorage = TokenStorage(_InMemorySecureStorage());
      await tokenStorage.save(
        StoredTokens(
          accessToken: _jwtWithRole('Customer'),
          refreshToken: 'offline-refresh',
          accessTokenExpiresAtUtc:
              DateTime.now().toUtc().subtract(const Duration(minutes: 5)),
        ),
      );

      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        throw DioException.connectionError(
          requestOptions: options,
          reason: 'No internet connection',
        );
      });

      final repo = AuthRepositoryImpl(
        remote: AuthRemoteDatasource(dio),
        tokenStorage: tokenStorage,
      );

      final restored = await repo.restoreSession();
      expect(restored, isNotNull);
      expect(restored!.role, UserRole.customer);
      expect((await tokenStorage.read())?.refreshToken, 'offline-refresh');
    });
  });
}
