import 'package:dio/dio.dart';
import '../errors/app_failure.dart';

/// Maps Dio exceptions to typed [AppFailure] without leaking tokens or payloads.
abstract final class DioErrorMapper {
  static AppFailure map(DioException error) {
    if (error.type == DioExceptionType.connectionTimeout ||
        error.type == DioExceptionType.sendTimeout ||
        error.type == DioExceptionType.receiveTimeout ||
        error.type == DioExceptionType.connectionError) {
      return const NetworkFailure();
    }

    final status = error.response?.statusCode;
    final bodyMessage = _extractMessage(error.response?.data);

    switch (status) {
      case 400:
        return ValidationFailure(
          bodyMessage ?? 'Please check the information you entered.',
        );
      case 401:
        return UnauthorizedFailure(
          bodyMessage ?? 'Invalid credentials or expired session.',
        );
      case 403:
        return ForbiddenFailure(
          bodyMessage ?? 'This account or device is not permitted to sign in.',
        );
      case 409:
        return ConflictFailure(
          bodyMessage ?? 'An account with this email or phone already exists.',
        );
      case 428:
        return TermsRequiredFailure(
          bodyMessage ??
              'Please review and accept the updated terms to continue.',
        );
      case 429:
        return RateLimitedFailure(
          bodyMessage ?? 'Too many attempts. Please wait and try again.',
        );
      default:
        if (status != null && status >= 500) {
          return ServerFailure(
            bodyMessage ?? 'Server error. Please try again shortly.',
            status,
          );
        }
        return UnknownFailure(bodyMessage ?? 'Request failed.');
    }
  }

  static String? _extractMessage(Object? data) {
    if (data is Map<String, dynamic>) {
      final candidates = [data['error'], data['detail'], data['title']];
      for (final value in candidates) {
        if (value is String && value.trim().isNotEmpty) {
          return value.trim();
        }
      }
    }
    return null;
  }
}
