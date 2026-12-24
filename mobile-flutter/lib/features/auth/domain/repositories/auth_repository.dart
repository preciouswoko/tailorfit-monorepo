import '../../../legal/domain/entities/legal_document.dart';
import '../entities/auth_session.dart';
import '../entities/user_role.dart';
import '../../../../shared/entities/gender.dart';

abstract interface class AuthRepository {
  Future<AuthSession?> restoreSession();

  Future<AuthSession> register({
    required String email,
    required String password,
    required String fullName,
    required UserRole role,
    required List<TermsReference> acceptedTerms,
    String? phoneNumber,
    Gender? gender,
  });

  Future<LoginOutcome> login({
    required String identifier,
    required String password,
  });

  Future<AuthSession> verifyLogin({
    required String challengeId,
    required String code,
  });

  Future<AuthSession> refreshSession(String refreshToken);

  Future<void> logout();

  Future<void> requestPasswordReset(String email);

  Future<void> confirmPasswordReset({
    required String token,
    required String newPassword,
  });
}
