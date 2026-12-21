import 'package:dio/dio.dart';
import '../errors/app_failure.dart';

/// Maps [DioException] into safe, typed [AppFailure] instances without leaking
/// internal stack traces or sensitive payloads.
abstract final class DioErrorMapper {
  static const List<String> _knownFieldNames = [
    'fullName',
    'relationship',
    'phoneNumber',
    'email',
    'address',
    'occupation',
    'idType',
    'idNumber',
    'password',
    'code',
    'token',
  ];

  static AppFailure map(DioException error) {
    if (error.type == DioExceptionType.connectionTimeout ||
        error.type == DioExceptionType.sendTimeout ||
        error.type == DioExceptionType.receiveTimeout ||
        error.type == DioExceptionType.connectionError) {
      return const NetworkFailure(
        'Unable to reach TailorFit. Check your internet connection and try again.',
      );
    }

    final statusCode = error.response?.statusCode;
    final data = error.response?.data;
    final serverMessage = _extractMessage(data);

    switch (statusCode) {
      case 400:
        return ValidationFailure(
          serverMessage ?? 'Please check your details and try again.',
          statusCode: 400,
          fieldErrors: extractFieldErrors(data, serverMessage),
        );
      case 401:
        return UnauthorizedFailure(
          serverMessage ?? 'Your session has expired. Please sign in again.',
        );
      case 402:
        return PaymentRequiredFailure(
          serverMessage ??
              'You have used all of your free scans for this month. Upgrade to Premium or enter your measurements manually.',
        );
      case 403:
        return ForbiddenFailure(
          serverMessage ?? 'You do not have permission for this action.',
        );
      case 404:
        return NotFoundFailure(
          serverMessage ?? 'The requested item was not found.',
        );
      case 409:
        return ConflictFailure(
          serverMessage ?? 'This action conflicts with existing data.',
        );
      case 428:
        if (data is Map<String, dynamic> &&
            data['code'] == 'terms_acceptance_required') {
          return TermsRequiredFailure(
            serverMessage ?? 'Please review and accept the updated terms.',
          );
        }
        return PreconditionRequiredFailure(
          serverMessage ??
              'A required confirmation or consent is needed before continuing.',
        );
      case 429:
        return RateLimitedFailure(
          serverMessage ?? 'Too many attempts. Please wait a moment.',
        );
      default:
        if (statusCode != null && statusCode >= 500) {
          return ServerFailure(
            'TailorFit is temporarily unavailable. Please try again shortly.',
            statusCode,
          );
        }
        return UnknownFailure(
          serverMessage ?? 'Something went wrong. Please try again.',
        );
    }
  }

  /// Maps errors from direct object-storage (R2) uploads where no TailorFit
  /// session token is sent. Never maps storage 401/403 responses to
  /// [UnauthorizedFailure] ("session expired").
  static AppFailure mapUpload(DioException error) {
    if (error.type == DioExceptionType.connectionTimeout ||
        error.type == DioExceptionType.sendTimeout ||
        error.type == DioExceptionType.receiveTimeout ||
        error.type == DioExceptionType.connectionError) {
      return const NetworkFailure(
        'Unable to upload your file. Check your internet connection and try again.',
      );
    }

    final statusCode = error.response?.statusCode;
    if (statusCode == 503) {
      return const ServerFailure(
        'File upload is temporarily unavailable. Please try again shortly.',
        503,
      );
    }

    return ServerFailure(
      'Could not upload your file. Please try again.',
      statusCode,
    );
  }

  /// Extracts field-keyed validation errors from either ASP.NET ProblemDetails
  /// (`errors: { "FieldName": ["message"] }`) or TailorFit domain messages
  /// (`"phoneNumber must include..."`).
  static Map<String, String> extractFieldErrors(
    Object? data,
    String? serverMessage,
  ) {
    final result = <String, String>{};

    if (data is Map<String, dynamic>) {
      final rawErrors = data['errors'];
      if (rawErrors is Map) {
        for (final entry in rawErrors.entries) {
          final key = _normalizeFieldKey(entry.key.toString());
          final value = entry.value;
          if (value is List && value.isNotEmpty) {
            result[key] = value.first.toString();
          } else if (value is String && value.isNotEmpty) {
            result[key] = value;
          }
        }
      }
    }

    if (result.isEmpty && serverMessage != null && serverMessage.isNotEmpty) {
      final lower = serverMessage.toLowerCase();
      for (final field in _knownFieldNames) {
        if (lower.startsWith(field.toLowerCase())) {
          result[field] = serverMessage;
          break;
        }
      }
      if (result.isEmpty) {
        if (lower.contains('own guarantor') || lower.contains('phone')) {
          result['phoneNumber'] = serverMessage;
        } else if (lower.contains('id number')) {
          result['idNumber'] = serverMessage;
        }
      }
    }

    return result;
  }

  static String _normalizeFieldKey(String raw) {
    final cleaned = raw.startsWith(r'$.') ? raw.substring(2) : raw;
    if (cleaned.isEmpty) return cleaned;
    return cleaned[0].toLowerCase() + cleaned.substring(1);
  }

  static String? _extractMessage(Object? data) {
    if (data is Map<String, dynamic>) {
      final value = data['error'] ?? data['message'] ?? data['detail'];
      if (value is String && value.trim().isNotEmpty) {
        return value.trim();
      }
    }
    return null;
  }
}
