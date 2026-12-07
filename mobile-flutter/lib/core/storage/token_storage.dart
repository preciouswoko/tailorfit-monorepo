import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'secure_storage.dart';

class StoredTokens {
  final String accessToken;
  final String refreshToken;
  final DateTime accessTokenExpiresAtUtc;

  const StoredTokens({
    required this.accessToken,
    required this.refreshToken,
    required this.accessTokenExpiresAtUtc,
  });

  bool isAccessTokenExpired({
    DateTime? nowUtc,
    Duration leeway = const Duration(seconds: 30),
  }) {
    final current = (nowUtc ?? DateTime.now().toUtc()).add(leeway);
    return !accessTokenExpiresAtUtc.isAfter(current);
  }
}

/// Persists access and refresh tokens strictly in secure storage.
class TokenStorage {
  static const String _accessTokenKey = 'tf_access_token';
  static const String _refreshTokenKey = 'tf_refresh_token';
  static const String _accessExpiryKey = 'tf_access_expiry_utc';

  final SecureStorage _secureStorage;

  const TokenStorage(this._secureStorage);

  Future<void> save(StoredTokens tokens) async {
    await _secureStorage.write(_accessTokenKey, tokens.accessToken);
    await _secureStorage.write(_refreshTokenKey, tokens.refreshToken);
    await _secureStorage.write(
      _accessExpiryKey,
      tokens.accessTokenExpiresAtUtc.toUtc().toIso8601String(),
    );
  }

  Future<StoredTokens?> read() async {
    final accessToken = await _secureStorage.read(_accessTokenKey);
    final refreshToken = await _secureStorage.read(_refreshTokenKey);
    final expiryRaw = await _secureStorage.read(_accessExpiryKey);
    if (accessToken == null ||
        accessToken.isEmpty ||
        refreshToken == null ||
        refreshToken.isEmpty) {
      return null;
    }
    final expiry =
        expiryRaw != null ? DateTime.tryParse(expiryRaw)?.toUtc() : null;
    return StoredTokens(
      accessToken: accessToken,
      refreshToken: refreshToken,
      accessTokenExpiresAtUtc:
          expiry ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
    );
  }

  Future<void> clear() async {
    await _secureStorage.delete(_accessTokenKey);
    await _secureStorage.delete(_refreshTokenKey);
    await _secureStorage.delete(_accessExpiryKey);
  }
}

final tokenStorageProvider = Provider<TokenStorage>((ref) {
  return TokenStorage(ref.watch(secureStorageProvider));
});
