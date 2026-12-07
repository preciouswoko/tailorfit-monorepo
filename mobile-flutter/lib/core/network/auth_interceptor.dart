import 'dart:async';

import 'package:dio/dio.dart';
import '../constants/api_paths.dart';
import '../storage/device_id_provider.dart';
import '../storage/token_storage.dart';

typedef TokenRefreshCallback = Future<StoredTokens?> Function(
  String refreshToken,
);
typedef SessionExpiredCallback = Future<void> Function();
typedef TermsRequiredCallback = void Function();

/// Attaches `Authorization: Bearer` and `X-TailorFit-Device-Id`,
/// refreshes access tokens automatically on 401 (single-flight), and triggers
/// the terms re-acceptance gate when the API returns 428 `terms_acceptance_required`.
class AuthInterceptor extends Interceptor {
  static const String _retriedKey = 'tf_auth_retried';
  static const Set<String> _unauthenticatedPaths = {
    ApiPaths.authRegister,
    ApiPaths.authLogin,
    ApiPaths.authLoginVerify,
    ApiPaths.authRefresh,
    ApiPaths.authPasswordResetRequest,
    ApiPaths.authPasswordResetConfirm,
    ApiPaths.legalDocumentsCurrent,
  };

  final Dio _dio;
  final TokenStorage _tokenStorage;
  final DeviceIdStore _deviceIdStore;
  final TokenRefreshCallback _onRefresh;
  final SessionExpiredCallback _onSessionExpired;
  final TermsRequiredCallback _onTermsRequired;

  Completer<StoredTokens?>? _refreshInFlight;

  AuthInterceptor({
    required Dio dio,
    required TokenStorage tokenStorage,
    required DeviceIdStore deviceIdStore,
    required TokenRefreshCallback onRefresh,
    required SessionExpiredCallback onSessionExpired,
    required TermsRequiredCallback onTermsRequired,
  })  : _dio = dio,
        _tokenStorage = tokenStorage,
        _deviceIdStore = deviceIdStore,
        _onRefresh = onRefresh,
        _onSessionExpired = onSessionExpired,
        _onTermsRequired = onTermsRequired;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    final deviceId = await _deviceIdStore.getOrCreate();
    options.headers['X-TailorFit-Device-Id'] = deviceId;

    if (!_isUnauthenticatedPath(options.path)) {
      final tokens = await _tokenStorage.read();
      if (tokens != null && tokens.accessToken.isNotEmpty) {
        options.headers['Authorization'] = 'Bearer ${tokens.accessToken}';
      }
    }
    handler.next(options);
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final status = err.response?.statusCode;
    final requestOptions = err.requestOptions;

    if (status == 428 && _isTermsGateResponse(err.response?.data)) {
      _onTermsRequired();
      handler.next(err);
      return;
    }

    final alreadyRetried = requestOptions.extra[_retriedKey] == true;
    if (status != 401 ||
        alreadyRetried ||
        _isUnauthenticatedPath(requestOptions.path)) {
      handler.next(err);
      return;
    }

    final refreshed = await _refreshTokensSingleFlight();
    if (refreshed == null) {
      await _tokenStorage.clear();
      await _onSessionExpired();
      handler.next(err);
      return;
    }

    requestOptions.extra[_retriedKey] = true;
    requestOptions.headers['Authorization'] = 'Bearer ${refreshed.accessToken}';

    try {
      final retriedResponse = await _dio.fetch<dynamic>(requestOptions);
      handler.resolve(retriedResponse);
    } on DioException catch (retryError) {
      handler.next(retryError);
    }
  }

  Future<StoredTokens?> _refreshTokensSingleFlight() async {
    if (_refreshInFlight != null) {
      return _refreshInFlight!.future;
    }

    final completer = Completer<StoredTokens?>();
    _refreshInFlight = completer;

    try {
      final current = await _tokenStorage.read();
      if (current == null || current.refreshToken.isEmpty) {
        completer.complete(null);
        return null;
      }
      final updated = await _onRefresh(current.refreshToken);
      if (updated != null) {
        await _tokenStorage.save(updated);
      }
      completer.complete(updated);
      return updated;
    } catch (_) {
      completer.complete(null);
      return null;
    } finally {
      _refreshInFlight = null;
    }
  }

  bool _isUnauthenticatedPath(String path) {
    return _unauthenticatedPaths.any((p) => path.endsWith(p));
  }

  bool _isTermsGateResponse(Object? data) {
    if (data is Map<String, dynamic>) {
      return data['code'] == 'terms_acceptance_required';
    }
    return false;
  }
}
