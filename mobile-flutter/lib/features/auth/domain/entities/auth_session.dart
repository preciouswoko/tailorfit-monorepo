import 'user_role.dart';

class AuthSession {
  final String userId;
  final String email;
  final UserRole role;
  final String accessToken;
  final String refreshToken;
  final DateTime accessTokenExpiresAtUtc;

  const AuthSession({
    required this.userId,
    required this.email,
    required this.role,
    required this.accessToken,
    required this.refreshToken,
    required this.accessTokenExpiresAtUtc,
  });
}

class LoginChallenge {
  final String challengeId;
  final String sentTo;
  final DateTime expiresAtUtc;

  const LoginChallenge({
    required this.challengeId,
    required this.sentTo,
    required this.expiresAtUtc,
  });
}

sealed class LoginOutcome {
  const LoginOutcome();
}

final class LoginAuthenticated extends LoginOutcome {
  final AuthSession session;
  const LoginAuthenticated(this.session);
}

final class LoginVerificationRequired extends LoginOutcome {
  final LoginChallenge challenge;
  const LoginVerificationRequired(this.challenge);
}
