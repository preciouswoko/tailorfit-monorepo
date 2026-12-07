import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/jwt_decoder.dart';
import '../../domain/entities/auth_session.dart';
import '../../domain/entities/user_role.dart';

abstract final class AuthModels {
  static AuthSession sessionFromJson(Map<String, dynamic> json) {
    final token = json['token'] as String;
    final roleClaim = _safeRoleFromJwt(token) ?? json['role'] as String?;
    final role = UserRole.fromClaim(roleClaim);
    if (role == null) {
      throw const ForbiddenFailure(
        'This account role is not supported on the mobile app.',
      );
    }
    return AuthSession(
      userId: json['userId'] as String,
      email: json['email'] as String,
      role: role,
      accessToken: token,
      refreshToken: json['refreshToken'] as String,
      accessTokenExpiresAtUtc:
          DateTime.parse(json['accessTokenExpiresAtUtc'] as String).toUtc(),
    );
  }

  static LoginChallenge challengeFromJson(Map<String, dynamic> json) {
    return LoginChallenge(
      challengeId: json['challengeId'] as String,
      sentTo: json['sentTo'] as String,
      expiresAtUtc: DateTime.parse(json['expiresAtUtc'] as String).toUtc(),
    );
  }

  static String? _safeRoleFromJwt(String token) {
    try {
      return JwtDecoder.extractRole(token);
    } on FormatException {
      return null;
    }
  }
}
