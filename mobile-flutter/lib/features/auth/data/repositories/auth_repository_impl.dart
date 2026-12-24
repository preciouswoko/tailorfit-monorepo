import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/auth_interceptor.dart';
import '../../../../core/network/token_refresher.dart';
import '../../../../core/storage/token_storage.dart';
import '../../../../core/utils/jwt_decoder.dart';
import '../../../legal/domain/entities/legal_document.dart';
import '../../domain/entities/auth_session.dart';
import '../../domain/entities/user_role.dart';
import '../../domain/repositories/auth_repository.dart';
import '../datasources/auth_remote_datasource.dart';
import '../../../../shared/entities/gender.dart';

class AuthRepositoryImpl implements AuthRepository {
  final AuthRemoteDatasource _remote;
  final TokenStorage _tokenStorage;
  final TokenRefresher? _tokenRefresher;

  const AuthRepositoryImpl({
    required AuthRemoteDatasource remote,
    required TokenStorage tokenStorage,
    TokenRefresher? tokenRefresher,
  })  : _remote = remote,
        _tokenStorage = tokenStorage,
        _tokenRefresher = tokenRefresher;

  @override
  Future<AuthSession?> restoreSession() async {
    final stored = await _tokenStorage.read();
    if (stored == null) return null;

    if (!stored.isAccessTokenExpired()) {
      final restored = _sessionFromStoredTokens(stored);
      if (restored != null) return restored;
    }

    if (_tokenRefresher != null) {
      final result = await _tokenRefresher.refresh(
        rejectedAccessToken: stored.accessToken,
      );
      switch (result) {
        case TokenRefreshSucceeded(:final tokens):
          return _sessionFromStoredTokens(tokens);
        case TokenRefreshRejected():
          await _tokenStorage.clear();
          return null;
        case TokenRefreshTransientFailure():
          return _sessionFromStoredTokens(stored);
      }
    }

    try {
      return await refreshSession(stored.refreshToken);
    } on UnauthorizedFailure {
      await _tokenStorage.clear();
      return null;
    } on ValidationFailure {
      await _tokenStorage.clear();
      return null;
    } on ForbiddenFailure {
      await _tokenStorage.clear();
      return null;
    } on AppFailure {
      // Network error, timeout, or 5xx: preserve stored tokens so the next
      // online API call refreshes automatically via AuthInterceptor.
      return _sessionFromStoredTokens(stored);
    }
  }

  @override
  Future<AuthSession> register({
    required String email,
    required String password,
    required String fullName,
    required UserRole role,
    required List<TermsReference> acceptedTerms,
    String? phoneNumber,
    Gender? gender,
  }) async {
    final session = await _remote.register(
      email: email,
      password: password,
      fullName: fullName,
      role: role,
      acceptedTerms: acceptedTerms,
      phoneNumber: phoneNumber,
      gender: gender,
    );
    await _persistSession(session);
    return session;
  }

  @override
  Future<LoginOutcome> login({
    required String identifier,
    required String password,
  }) async {
    final outcome = await _remote.login(
      identifier: identifier,
      password: password,
    );
    if (outcome is LoginAuthenticated) {
      await _persistSession(outcome.session);
    }
    return outcome;
  }

  @override
  Future<AuthSession> verifyLogin({
    required String challengeId,
    required String code,
  }) async {
    final session = await _remote.verifyLogin(
      challengeId: challengeId,
      code: code,
    );
    await _persistSession(session);
    return session;
  }

  @override
  Future<AuthSession> refreshSession(String refreshToken) async {
    final session = await _remote.refreshSession(refreshToken);
    await _persistSession(session);
    return session;
  }

  @override
  Future<void> logout() async {
    final stored = await _tokenStorage.read();
    try {
      if (stored != null && stored.refreshToken.isNotEmpty) {
        await _remote.logout(stored.refreshToken);
      }
    } on AppFailure {
      // Clear local session even if the server token was already invalidated.
    } finally {
      await _tokenStorage.clear();
    }
  }

  @override
  Future<void> requestPasswordReset(String email) {
    return _remote.requestPasswordReset(email);
  }

  @override
  Future<void> confirmPasswordReset({
    required String token,
    required String newPassword,
  }) {
    return _remote.confirmPasswordReset(token: token, newPassword: newPassword);
  }

  Future<void> _persistSession(AuthSession session) {
    return _tokenStorage.save(
      StoredTokens(
        accessToken: session.accessToken,
        refreshToken: session.refreshToken,
        accessTokenExpiresAtUtc: session.accessTokenExpiresAtUtc,
      ),
    );
  }

  AuthSession? _sessionFromStoredTokens(StoredTokens stored) {
    try {
      final userId = JwtDecoder.extractUserId(stored.accessToken);
      final role =
          UserRole.fromClaim(JwtDecoder.extractRole(stored.accessToken));
      final email = JwtDecoder.extractEmail(stored.accessToken) ?? '';
      if (userId == null || role == null || !role.isMobileRole) return null;
      return AuthSession(
        userId: userId,
        email: email,
        role: role,
        accessToken: stored.accessToken,
        refreshToken: stored.refreshToken,
        accessTokenExpiresAtUtc: stored.accessTokenExpiresAtUtc,
      );
    } on FormatException {
      return null;
    }
  }
}
