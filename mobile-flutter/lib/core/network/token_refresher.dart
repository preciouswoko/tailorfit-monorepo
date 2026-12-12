import 'dart:async';

import 'package:dio/dio.dart';

import '../storage/token_storage.dart';
import 'auth_interceptor.dart';

/// Single-flight coordinator for `/api/auth/refresh` shared across
/// [AuthInterceptor], `AuthRepositoryImpl.restoreSession()`, and SignalR's
/// `accessTokenFactory`. Because backend refresh tokens are single-use and
/// rotating, all callers must serialize through this instance.
class TokenRefresher {
  final TokenStorage _tokenStorage;
  final TokenRefreshCallback _onRefresh;

  Completer<TokenRefreshResult>? _inFlight;

  TokenRefresher({
    required TokenStorage tokenStorage,
    required TokenRefreshCallback onRefresh,
  })  : _tokenStorage = tokenStorage,
        _onRefresh = onRefresh;

  /// Refreshes tokens once across concurrent callers. When [rejectedAccessToken]
  /// is provided and a newer, unexpired access token is already persisted,
  /// returns the stored tokens directly without calling `/api/auth/refresh`.
  Future<TokenRefreshResult> refresh({String? rejectedAccessToken}) async {
    if (_inFlight != null) {
      return _inFlight!.future;
    }

    final completer = Completer<TokenRefreshResult>();
    _inFlight = completer;

    try {
      final current = await _tokenStorage.read();
      if (current == null || current.refreshToken.isEmpty) {
        const result = TokenRefreshRejected();
        completer.complete(result);
        return result;
      }

      if (rejectedAccessToken != null &&
          rejectedAccessToken.isNotEmpty &&
          current.accessToken != rejectedAccessToken &&
          !current.isAccessTokenExpired()) {
        final result = TokenRefreshSucceeded(current);
        completer.complete(result);
        return result;
      }

      final result = await _onRefresh(current.refreshToken);
      if (result is TokenRefreshSucceeded) {
        await _tokenStorage.save(result.tokens);
      }
      completer.complete(result);
      return result;
    } on DioException catch (e) {
      final status = e.response?.statusCode;
      final result = (status == 400 || status == 401 || status == 403)
          ? const TokenRefreshRejected()
          : const TokenRefreshTransientFailure();
      completer.complete(result);
      return result;
    } catch (_) {
      const result = TokenRefreshTransientFailure();
      completer.complete(result);
      return result;
    } finally {
      _inFlight = null;
    }
  }

  /// Returns a valid access token for non-Dio callers (such as SignalR),
  /// refreshing single-flight if the stored token has expired.
  Future<String> getFreshAccessToken() async {
    final stored = await _tokenStorage.read();
    if (stored == null) return '';
    if (!stored.isAccessTokenExpired()) {
      return stored.accessToken;
    }
    final result = await refresh(rejectedAccessToken: stored.accessToken);
    if (result is TokenRefreshSucceeded) {
      return result.tokens.accessToken;
    }
    return '';
  }
}
