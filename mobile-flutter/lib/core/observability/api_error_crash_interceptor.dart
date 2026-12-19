import 'package:dio/dio.dart';

import 'crash_reporter.dart';

final RegExp _uuidSegment = RegExp(
  r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$',
);
final RegExp _prefixedIdSegment = RegExp(
  r'^[A-Z]{2,5}-[A-Za-z0-9_-]{3,}$',
);
final RegExp _numericSegment = RegExp(r'^\d+$');
final RegExp _opaqueTokenSegment = RegExp(r'^[A-Za-z0-9_-]{16,}$');

/// Strips query strings and replaces dynamic resource identifiers with `:id`
/// so crash reports carry only route templates (never IDs, tokens, or query strings).
String sanitizeApiPath(String rawPath) {
  final withoutQuery = rawPath.split('?').first.split('#').first;
  String pathOnly = withoutQuery;
  if (withoutQuery.startsWith('http://') ||
      withoutQuery.startsWith('https://')) {
    pathOnly = Uri.tryParse(withoutQuery)?.path ?? '/';
  }
  if (pathOnly.isEmpty) return '/';

  final segments = pathOnly.split('/');
  final sanitized = segments.map((seg) {
    if (seg.isEmpty || seg.startsWith(':')) return seg;
    if (_uuidSegment.hasMatch(seg) ||
        _prefixedIdSegment.hasMatch(seg) ||
        _numericSegment.hasMatch(seg) ||
        _opaqueTokenSegment.hasMatch(seg)) {
      return ':id';
    }
    return seg;
  }).join('/');

  return sanitized.startsWith('/') ? sanitized : '/$sanitized';
}

/// Non-fatal exception descriptor logged for 5xx, timeout, and connectivity API errors.
/// Deliberately excludes headers, request/response bodies, and query strings.
class ApiFailureException implements Exception {
  final String method;
  final String pathTemplate;
  final int? statusCode;
  final String errorType;

  const ApiFailureException({
    required this.method,
    required this.pathTemplate,
    required this.statusCode,
    required this.errorType,
  });

  @override
  String toString() => statusCode != null
      ? 'ApiFailureException($method $pathTemplate -> HTTP $statusCode)'
      : 'ApiFailureException($method $pathTemplate -> $errorType)';
}

/// Dio interceptor that reports 5xx, timeout, and connection failures as non-fatal
/// Crashlytics events with method, sanitized path template, and status only.
/// Ignores 4xx responses (normal user errors) and request cancellations.
class ApiErrorCrashInterceptor extends Interceptor {
  final CrashReporter _reporter;

  ApiErrorCrashInterceptor(this._reporter);

  @override
  void onError(DioException err, ErrorInterceptorHandler handler) {
    final status = err.response?.statusCode;
    final isServerError = status != null && status >= 500;
    final isTransportFailure = status == null &&
        (err.type == DioExceptionType.connectionTimeout ||
            err.type == DioExceptionType.sendTimeout ||
            err.type == DioExceptionType.receiveTimeout ||
            err.type == DioExceptionType.connectionError);

    if (isServerError || isTransportFailure) {
      final method = err.requestOptions.method.toUpperCase();
      final pathTemplate = sanitizeApiPath(err.requestOptions.path);
      final report = ApiFailureException(
        method: method,
        pathTemplate: pathTemplate,
        statusCode: status,
        errorType: err.type.name,
      );
      _reporter.recordError(
        report,
        err.stackTrace,
        fatal: false,
        reason: status != null
            ? 'API $method $pathTemplate failed with HTTP $status'
            : 'API $method $pathTemplate failed (${err.type.name})',
      );
    }

    handler.next(err);
  }
}
