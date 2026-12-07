import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Environment configuration injected via `--dart-define`.
class AppConfig {
  final String apiBaseUrl;
  final Duration connectTimeout;
  final Duration receiveTimeout;

  const AppConfig({
    required this.apiBaseUrl,
    this.connectTimeout = const Duration(seconds: 15),
    this.receiveTimeout = const Duration(seconds: 30),
  });

  factory AppConfig.fromEnvironment() {
    const rawUrl = String.fromEnvironment(
      'API_BASE_URL',
      defaultValue: 'http://localhost',
    );
    return AppConfig(apiBaseUrl: rawUrl.replaceAll(RegExp(r'/+$'), ''));
  }
}

final appConfigProvider = Provider<AppConfig>((ref) {
  return AppConfig.fromEnvironment();
});
