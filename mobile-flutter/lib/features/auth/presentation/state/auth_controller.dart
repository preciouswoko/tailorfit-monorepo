import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/observability/client_error_reporter.dart';
import '../../../../core/storage/token_storage.dart';
import '../../../legal/domain/entities/legal_document.dart';
import '../../../legal/presentation/state/legal_provider.dart';
import '../../../onboarding/presentation/state/onboarding_provider.dart';
import '../../data/datasources/auth_remote_datasource.dart';
import '../../data/repositories/auth_repository_impl.dart';
import '../../domain/entities/auth_session.dart';
import '../../domain/entities/user_role.dart';
import '../../domain/repositories/auth_repository.dart';
import '../../../../shared/entities/gender.dart';

final authRepositoryProvider = Provider<AuthRepository>((ref) {
  return AuthRepositoryImpl(
    remote: AuthRemoteDatasource(ref.watch(apiClientProvider)),
    tokenStorage: ref.watch(tokenStorageProvider),
    tokenRefresher: ref.watch(tokenRefresherProvider),
  );
});

enum AuthStatus {
  initializing,
  unauthenticated,
  challengeRequired,
  authenticated,
  termsRequired,
}

class AuthState {
  final AuthStatus status;
  final AuthSession? session;
  final LoginChallenge? challenge;
  final bool isBusy;
  final String? errorMessage;

  /// The server refused the email or password, unlike a network or server fault.
  final bool credentialsRejected;

  const AuthState({
    required this.status,
    this.session,
    this.challenge,
    this.isBusy = false,
    this.errorMessage,
    this.credentialsRejected = false,
  });

  /// Someone's account is open on this device, even if new terms are waiting.
  bool get isSignedIn =>
      status == AuthStatus.authenticated || status == AuthStatus.termsRequired;

  const AuthState.initializing() : this(status: AuthStatus.initializing);

  AuthState copyWith({
    AuthStatus? status,
    AuthSession? session,
    LoginChallenge? challenge,
    bool? isBusy,
    String? errorMessage,
    bool credentialsRejected = false,
    bool clearError = false,
    bool clearChallenge = false,
    bool clearSession = false,
  }) {
    return AuthState(
      status: status ?? this.status,
      session: clearSession ? null : (session ?? this.session),
      challenge: clearChallenge ? null : (challenge ?? this.challenge),
      isBusy: isBusy ?? this.isBusy,
      errorMessage: clearError ? null : (errorMessage ?? this.errorMessage),
      credentialsRejected: credentialsRejected,
    );
  }
}

class AuthController extends Notifier<AuthState> {
  @override
  AuthState build() {
    ref.listen<int>(sessionExpiredSignalProvider, (_, __) {
      state = const AuthState(status: AuthStatus.unauthenticated);
    });
    ref.listen<int>(termsRequiredSignalProvider, (_, __) {
      if (state.status == AuthStatus.authenticated && state.session != null) {
        state = state.copyWith(status: AuthStatus.termsRequired);
      }
    });
    return const AuthState.initializing();
  }

  Future<void> initialize() async {
    try {
      await ref.read(onboardingCompletedProvider.notifier).load();
      final restored = await ref.read(authRepositoryProvider).restoreSession();
      if (restored != null) {
        await _activateSession(restored);
      } else {
        state = const AuthState(status: AuthStatus.unauthenticated);
      }
    } catch (_) {
      state = const AuthState(status: AuthStatus.unauthenticated);
    }
  }

  Future<bool> login({
    required String identifier,
    required String password,
  }) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      final outcome = await ref.read(authRepositoryProvider).login(
            identifier: identifier,
            password: password,
          );
      switch (outcome) {
        case LoginAuthenticated(:final session):
          return await _activateSession(session);
        case LoginVerificationRequired(:final challenge):
          state = AuthState(
            status: AuthStatus.challengeRequired,
            challenge: challenge,
          );
          return true;
      }
    } on AppFailure catch (f) {
      ref.read(clientErrorReporterProvider).report(
            route: '/login',
            errorType: f.errorCode,
            message: f.message,
            statusCode: f.statusCode,
            userEmail: identifier.trim(),
          );
      state = state.copyWith(
        isBusy: false,
        errorMessage: f.message,
        credentialsRejected: f is UnauthorizedFailure,
      );
      return false;
    }
  }

  Future<bool> verifyLogin({required String code}) async {
    final challenge = state.challenge;
    if (challenge == null) return false;
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      final session = await ref.read(authRepositoryProvider).verifyLogin(
            challengeId: challenge.challengeId,
            code: code,
          );
      return await _activateSession(session);
    } on AppFailure catch (f) {
      ref.read(clientErrorReporterProvider).report(
            route: '/login/verify',
            errorType: f.errorCode,
            message: f.message,
            statusCode: f.statusCode,
            userEmail: challenge.sentTo,
          );
      state = state.copyWith(isBusy: false, errorMessage: f.message);
      return false;
    }
  }

  Future<bool> register({
    required String email,
    required String password,
    required String fullName,
    required UserRole role,
    required List<TermsReference> acceptedTerms,
    String? phoneNumber,
    Gender? gender,
  }) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      final session = await ref.read(authRepositoryProvider).register(
            email: email,
            password: password,
            fullName: fullName,
            role: role,
            acceptedTerms: acceptedTerms,
            phoneNumber: phoneNumber,
            gender: gender,
          );
      return await _activateSession(session);
    } on AppFailure catch (f) {
      ref.read(clientErrorReporterProvider).report(
            route: '/register',
            errorType: f.errorCode,
            message: f.message,
            statusCode: f.statusCode,
            userEmail: email.trim(),
          );
      state = state.copyWith(isBusy: false, errorMessage: f.message);
      return false;
    }
  }

  Future<bool> _activateSession(AuthSession session) async {
    if (!session.role.isMobileRole) {
      await ref.read(authRepositoryProvider).logout();
      final msg = session.role == UserRole.admin
          ? '${session.email.isNotEmpty ? '${session.email} is an Admin account. ' : ''}Use the TailorFit admin portal, or sign in here with a Customer, Tailor, or Rider account.'
          : 'This account role is not supported on the mobile app.';
      ref.read(clientErrorReporterProvider).report(
            route: '/login',
            errorType: 'UnsupportedMobileRole',
            message: msg,
            statusCode: 403,
            userEmail: session.email,
          );
      state = AuthState(
        status: AuthStatus.unauthenticated,
        errorMessage: msg,
      );
      return false;
    }

    try {
      final terms = await ref.read(legalRepositoryProvider).getMyTermsStatus();
      if (!terms.allAccepted) {
        state = AuthState(
          status: AuthStatus.termsRequired,
          session: session,
        );
        return true;
      }
    } on UnauthorizedFailure {
      state = const AuthState(status: AuthStatus.unauthenticated);
      return false;
    } on AppFailure {
      // Allow offline or transient failures to proceed; the 428 interceptor
      // still enforces updated terms on the next gated API call.
    }

    state = AuthState(status: AuthStatus.authenticated, session: session);
    return true;
  }

  Future<bool> requestPasswordReset(String email) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      await ref.read(authRepositoryProvider).requestPasswordReset(email);
      state = state.copyWith(isBusy: false, clearError: true);
      return true;
    } on AppFailure catch (f) {
      ref.read(clientErrorReporterProvider).report(
            route: '/password-reset',
            errorType: f.errorCode,
            message: f.message,
            statusCode: f.statusCode,
            userEmail: email.trim(),
          );
      state = state.copyWith(isBusy: false, errorMessage: f.message);
      return false;
    }
  }

  Future<bool> confirmPasswordReset({
    required String token,
    required String newPassword,
  }) async {
    state = state.copyWith(isBusy: true, clearError: true);
    try {
      await ref.read(authRepositoryProvider).confirmPasswordReset(
            token: token,
            newPassword: newPassword,
          );
      state = const AuthState(status: AuthStatus.unauthenticated);
      return true;
    } on AppFailure catch (f) {
      ref.read(clientErrorReporterProvider).report(
            route: '/password-reset/confirm',
            errorType: f.errorCode,
            message: f.message,
            statusCode: f.statusCode,
          );
      state = state.copyWith(isBusy: false, errorMessage: f.message);
      return false;
    }
  }

  void markTermsAccepted() {
    if (state.session != null) {
      state = AuthState(
        status: AuthStatus.authenticated,
        session: state.session,
      );
    }
  }

  void cancelChallenge() {
    state = const AuthState(status: AuthStatus.unauthenticated);
  }

  void clearError() {
    state = state.copyWith(clearError: true);
  }

  Future<void> logout() async {
    state = state.copyWith(isBusy: true, clearError: true);
    await ref.read(authRepositoryProvider).logout();
    state = const AuthState(status: AuthStatus.unauthenticated);
  }

  /// Ends the local session after prolonged inactivity and shows a clear notice
  /// on the Sign In screen.
  Future<void> signOutForInactivity({required int timeoutMinutes}) async {
    if (state.status != AuthStatus.authenticated &&
        state.status != AuthStatus.termsRequired) {
      return;
    }
    await ref.read(authRepositoryProvider).logout();
    final label = timeoutMinutes == 60 ? '1 hour' : '$timeoutMinutes minutes';
    state = AuthState(
      status: AuthStatus.unauthenticated,
      errorMessage:
          'You were signed out after $label of inactivity. Please sign in again.',
    );
  }

  /// Clears locally stored tokens without calling `/api/auth/logout` (used
  /// after `/api/security/me/sign-out-everywhere` already revoked all sessions).
  Future<void> clearLocalSession() async {
    await ref.read(tokenStorageProvider).clear();
    state = const AuthState(status: AuthStatus.unauthenticated);
  }
}

final authControllerProvider = NotifierProvider<AuthController, AuthState>(
  AuthController.new,
);
