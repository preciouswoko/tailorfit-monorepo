import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/app/router/app_router.dart';
import 'package:tailorfit_mobile/core/utils/jwt_decoder.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';

String _buildUnsignedJwt(Map<String, dynamic> payload) {
  final header =
      base64Url.encode(utf8.encode(jsonEncode({'alg': 'HS256', 'typ': 'JWT'})));
  final body = base64Url.encode(utf8.encode(jsonEncode(payload)));
  return '${header.replaceAll('=', '')}.${body.replaceAll('=', '')}.signature';
}

AuthSession _sessionFor(UserRole role) {
  return AuthSession(
    userId: 'user-1',
    email: '${role.apiValue.toLowerCase()}@tailorfit.test',
    role: role,
    accessToken: 'token',
    refreshToken: 'refresh',
    accessTokenExpiresAtUtc:
        DateTime.now().toUtc().add(const Duration(minutes: 15)),
  );
}

void main() {
  group('JwtDecoder', () {
    test('extracts Microsoft ClaimTypes role, userId, email, and expiry', () {
      final token = _buildUnsignedJwt({
        'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier':
            'u-42',
        'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress':
            'tailor@example.com',
        'http://schemas.microsoft.com/ws/2008/06/identity/claims/role':
            'Tailor',
        'exp': 1800000000,
      });

      expect(JwtDecoder.extractUserId(token), 'u-42');
      expect(JwtDecoder.extractEmail(token), 'tailor@example.com');
      expect(JwtDecoder.extractRole(token), 'Tailor');
      expect(
          UserRole.fromClaim(JwtDecoder.extractRole(token)), UserRole.tailor);
      expect(
        JwtDecoder.extractExpiryUtc(token),
        DateTime.fromMillisecondsSinceEpoch(1800000000 * 1000, isUtc: true),
      );
    });

    test('extracts standard short claim names', () {
      final token = _buildUnsignedJwt({
        'sub': 'u-99',
        'email': 'rider@example.com',
        'role': 'Rider',
      });

      expect(JwtDecoder.extractUserId(token), 'u-99');
      expect(JwtDecoder.extractEmail(token), 'rider@example.com');
      expect(UserRole.fromClaim(JwtDecoder.extractRole(token)), UserRole.rider);
    });

    test(
        'returns null for unknown role claim and has no mobile shell for Admin',
        () {
      expect(UserRole.fromClaim('SuperAdmin'), isNull);
      expect(UserRole.fromClaim(''), isNull);
      expect(UserRole.admin.isMobileRole, isFalse);
      expect(UserRole.admin.shellRoute, isNull);
    });

    test('throws FormatException for malformed JWT', () {
      expect(
          () => JwtDecoder.decodePayload('not-a-jwt'), throwsFormatException);
    });
  });

  group('resolveAppRedirect (role and gate routing)', () {
    test('routes initializing state to /splash except password reset deep link',
        () {
      expect(
        resolveAppRedirect(
          authState: const AuthState.initializing(),
          onboardingCompleted: false,
          location: '/login',
        ),
        '/splash',
      );
      expect(
        resolveAppRedirect(
          authState: const AuthState.initializing(),
          onboardingCompleted: false,
          location: '/password-reset/confirm',
        ),
        isNull,
      );
    });

    test('routes first-time unauthenticated user to /onboarding', () {
      expect(
        resolveAppRedirect(
          authState: const AuthState(status: AuthStatus.unauthenticated),
          onboardingCompleted: false,
          location: '/splash',
        ),
        '/onboarding',
      );
    });

    test('routes returning unauthenticated user to /login', () {
      expect(
        resolveAppRedirect(
          authState: const AuthState(status: AuthStatus.unauthenticated),
          onboardingCompleted: true,
          location: '/customer',
        ),
        '/login',
      );
    });

    test('routes login challenge to /login/verify', () {
      final state = AuthState(
        status: AuthStatus.challengeRequired,
        challenge: LoginChallenge(
          challengeId: 'ch-1',
          sentTo: 'u***@example.com',
          expiresAtUtc: DateTime.now().toUtc().add(const Duration(minutes: 10)),
        ),
      );
      expect(
        resolveAppRedirect(
          authState: state,
          onboardingCompleted: true,
          location: '/login',
        ),
        '/login/verify',
      );
    });

    test('routes HTTP 428 terms gate to /legal/reaccept', () {
      final state = AuthState(
        status: AuthStatus.termsRequired,
        session: _sessionFor(UserRole.customer),
      );
      expect(
        resolveAppRedirect(
          authState: state,
          onboardingCompleted: true,
          location: '/customer',
        ),
        '/legal/reaccept',
      );
    });

    test('routes authenticated users to their role shell', () {
      for (final entry in {
        UserRole.customer: '/customer',
        UserRole.tailor: '/tailor',
        UserRole.rider: '/rider',
      }.entries) {
        final state = AuthState(
          status: AuthStatus.authenticated,
          session: _sessionFor(entry.key),
        );
        expect(
          resolveAppRedirect(
            authState: state,
            onboardingCompleted: true,
            location: '/login',
          ),
          entry.value,
        );
        expect(
          resolveAppRedirect(
            authState: state,
            onboardingCompleted: true,
            location: entry.value,
          ),
          isNull,
        );
      }
    });
  });
}
