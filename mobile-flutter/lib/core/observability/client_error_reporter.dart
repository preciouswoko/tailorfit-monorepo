import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../constants/api_paths.dart';
import '../network/api_client.dart';

/// Fire-and-forget client error reporter that sends sanitized error details
/// (including affected user email when available) to `POST /api/client-errors`
/// so they appear in the Admin Portal Error Logs dashboard.
class ClientErrorReporter {
  final Dio _dio;
  final String _platform;

  ClientErrorReporter(this._dio, {String? platform})
      : _platform = platform ?? _detectPlatform();

  static String _detectPlatform() {
    if (kIsWeb) return 'Web';
    return switch (defaultTargetPlatform) {
      TargetPlatform.android => 'Android',
      TargetPlatform.iOS => 'iOS',
      TargetPlatform.windows => 'Windows',
      TargetPlatform.macOS => 'macOS',
      TargetPlatform.linux => 'Linux',
      TargetPlatform.fuchsia => 'Fuchsia',
    };
  }

  void report({
    required String route,
    required String errorType,
    required String message,
    int? statusCode,
    String? userEmail,
  }) {
    final cleanMsg = message.trim();
    if (cleanMsg.isEmpty) return;

    unawaited(_send(
      route: route,
      errorType: errorType,
      message: cleanMsg,
      statusCode: statusCode,
      userEmail: userEmail,
    ));
  }

  Future<void> _send({
    required String route,
    required String errorType,
    required String message,
    int? statusCode,
    String? userEmail,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.clientErrors,
        data: <String, dynamic>{
          'source': 'Mobile',
          'route': route,
          'errorType': errorType,
          'message': message,
          if (statusCode != null) 'statusCode': statusCode,
          if (userEmail != null && userEmail.trim().isNotEmpty)
            'userEmail': userEmail.trim(),
          'platform': _platform,
          'appVersion': '1.1.0',
        },
      );
    } catch (_) {
      // Never disrupt app flows if error reporting fails offline.
    }
  }
}

final clientErrorReporterProvider = Provider<ClientErrorReporter>((ref) {
  return ClientErrorReporter(ref.watch(refreshDioProvider));
});
