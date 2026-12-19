import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../config/app_config.dart';
import '../constants/api_paths.dart';
import '../observability/api_error_crash_interceptor.dart';
import '../observability/observability_providers.dart';
import '../storage/device_id_provider.dart';
import '../storage/token_storage.dart';
import 'auth_interceptor.dart';
import 'tls_pinning.dart';
import 'token_refresher.dart';

/// Signals raised by the HTTP interceptor and observed by the auth controller.
final sessionExpiredSignalProvider = StateProvider<int>((ref) => 0);
final termsRequiredSignalProvider = StateProvider<int>((ref) => 0);

/// Plain Dio instance without auth interceptors (used for `/api/auth/refresh`
/// so refresh calls never recurse through [AuthInterceptor]).
final refreshDioProvider = Provider<Dio>((ref) {
  final config = ref.watch(appConfigProvider);
  final dio = Dio(
    BaseOptions(
      baseUrl: config.apiBaseUrl,
      connectTimeout: config.connectTimeout,
      receiveTimeout: config.receiveTimeout,
      headers: const {'Content-Type': 'application/json'},
    ),
  );
  configureTlsPinning(dio, config);
  return dio;
});

/// Single-flight refresher shared by Dio, session restore, and SignalR.
final tokenRefresherProvider = Provider<TokenRefresher>((ref) {
  final tokenStorage = ref.watch(tokenStorageProvider);
  final deviceIdStore = ref.watch(deviceIdStoreProvider);
  final refreshDio = ref.watch(refreshDioProvider);

  return TokenRefresher(
    tokenStorage: tokenStorage,
    onRefresh: (refreshToken) async {
      try {
        final deviceId = await deviceIdStore.getOrCreate();
        final response = await refreshDio.post<Map<String, dynamic>>(
          ApiPaths.authRefresh,
          data: {'refreshToken': refreshToken},
          options: Options(headers: {'X-TailorFit-Device-Id': deviceId}),
        );
        final data = response.data;
        if (response.statusCode == 200 && data != null) {
          return TokenRefreshSucceeded(
            StoredTokens(
              accessToken: data['token'] as String,
              refreshToken: data['refreshToken'] as String,
              accessTokenExpiresAtUtc:
                  DateTime.parse(data['accessTokenExpiresAtUtc'] as String)
                      .toUtc(),
            ),
          );
        }
        return const TokenRefreshTransientFailure();
      } on DioException catch (e) {
        final status = e.response?.statusCode;
        if (status == 400 || status == 401 || status == 403) {
          return const TokenRefreshRejected();
        }
        return const TokenRefreshTransientFailure();
      }
    },
  );
});

/// Main authenticated Dio client shared across all remote datasources.
final apiClientProvider = Provider<Dio>((ref) {
  final config = ref.watch(appConfigProvider);
  final tokenStorage = ref.watch(tokenStorageProvider);
  final deviceIdStore = ref.watch(deviceIdStoreProvider);
  final tokenRefresher = ref.watch(tokenRefresherProvider);

  final dio = Dio(
    BaseOptions(
      baseUrl: config.apiBaseUrl,
      connectTimeout: config.connectTimeout,
      receiveTimeout: config.receiveTimeout,
      headers: const {'Content-Type': 'application/json'},
    ),
  );
  configureTlsPinning(dio, config);

  dio.interceptors.add(
    AuthInterceptor(
      dio: dio,
      tokenStorage: tokenStorage,
      deviceIdStore: deviceIdStore,
      tokenRefresher: tokenRefresher,
      onRefresh: (_) => tokenRefresher.refresh(),
      onSessionExpired: () async {
        ref.read(sessionExpiredSignalProvider.notifier).state++;
      },
      onTermsRequired: () {
        ref.read(termsRequiredSignalProvider.notifier).state++;
      },
    ),
  );

  dio.interceptors.add(ApiErrorCrashInterceptor(ref.watch(crashReporterProvider)));

  return dio;
});
