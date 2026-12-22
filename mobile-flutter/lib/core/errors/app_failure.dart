/// Typed failures surfaced from data/network layers to domain & presentation.
sealed class AppFailure implements Exception {
  final String message;
  final int? statusCode;

  const AppFailure(this.message, {this.statusCode});

  /// Stable, non-obfuscated failure name safe for release builds compiled with
  /// `--obfuscate` (unlike `runtimeType.toString()`).
  String get errorCode => switch (this) {
        NetworkFailure() => 'NetworkFailure',
        ValidationFailure() => 'ValidationFailure',
        UnauthorizedFailure() => 'UnauthorizedFailure',
        PaymentRequiredFailure() => 'PaymentRequiredFailure',
        ForbiddenFailure() => 'ForbiddenFailure',
        NotFoundFailure() => 'NotFoundFailure',
        ConflictFailure() => 'ConflictFailure',
        TermsRequiredFailure() => 'TermsRequiredFailure',
        PreconditionRequiredFailure() => 'PreconditionRequiredFailure',
        RateLimitedFailure() => 'RateLimitedFailure',
        ServerFailure() => 'ServerFailure',
        UnknownFailure() => 'UnknownFailure',
      };

  @override
  String toString() => message;
}

final class NetworkFailure extends AppFailure {
  const NetworkFailure([
    super.message =
        'Unable to reach TailorFit. Check your internet connection.',
  ]);
}

final class ValidationFailure extends AppFailure {
  final Map<String, String> fieldErrors;

  const ValidationFailure(
    super.message, {
    super.statusCode = 400,
    this.fieldErrors = const {},
  });
}

final class UnauthorizedFailure extends AppFailure {
  const UnauthorizedFailure([
    super.message = 'Your session has expired. Please sign in again.',
  ]) : super(statusCode: 401);
}

final class PaymentRequiredFailure extends AppFailure {
  const PaymentRequiredFailure([
    super.message =
        'You have used all of your free scans for this month. Upgrade to Premium or enter your measurements manually.',
  ]) : super(statusCode: 402);
}

final class ForbiddenFailure extends AppFailure {
  const ForbiddenFailure([
    super.message = 'You do not have permission to perform this action.',
  ]) : super(statusCode: 403);
}

final class NotFoundFailure extends AppFailure {
  const NotFoundFailure([
    super.message = 'The requested item was not found.',
  ]) : super(statusCode: 404);
}

final class ConflictFailure extends AppFailure {
  const ConflictFailure(super.message) : super(statusCode: 409);
}

final class TermsRequiredFailure extends AppFailure {
  const TermsRequiredFailure([
    super.message = 'Please review and accept the updated terms to continue.',
  ]) : super(statusCode: 428);
}

final class PreconditionRequiredFailure extends AppFailure {
  const PreconditionRequiredFailure([
    super.message = 'A required confirmation or consent is needed first.',
  ]) : super(statusCode: 428);
}

base class RateLimitedFailure extends AppFailure {
  const RateLimitedFailure([
    super.message = 'Too many attempts. Please wait a moment and try again.',
  ]) : super(statusCode: 429);
}

final class ServerFailure extends AppFailure {
  const ServerFailure([
    super.message = 'Something went wrong on our side. Please try again.',
    int? statusCode,
  ]) : super(statusCode: statusCode);
}

final class UnknownFailure extends AppFailure {
  const UnknownFailure([
    super.message = 'An unexpected error occurred. Please try again.',
  ]);
}
