import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Environment configuration injected via `--dart-define`.
class AppConfig {
  final String apiBaseUrl;
  final String googleMapsApiKey;
  final String paymentCallbackUrl;
  final Duration connectTimeout;
  final Duration receiveTimeout;

  const AppConfig({
    required this.apiBaseUrl,
    this.googleMapsApiKey = '',
    this.paymentCallbackUrl = '',
    this.connectTimeout = const Duration(seconds: 15),
    this.receiveTimeout = const Duration(seconds: 30),
  });

  bool get hasGoogleMapsApiKey => googleMapsApiKey.trim().isNotEmpty;

  factory AppConfig.fromEnvironment() {
    const rawUrl = String.fromEnvironment('API_BASE_URL');
    const rawMapsKey = String.fromEnvironment('GOOGLE_MAPS_API_KEY');
    const rawCallbackUrl = String.fromEnvironment('PAYMENT_CALLBACK_URL');
    final fallbackUrl =
        (!kIsWeb && defaultTargetPlatform == TargetPlatform.android)
            ? 'http://10.0.2.2'
            : 'http://localhost';
    final effective = rawUrl.isNotEmpty ? rawUrl : fallbackUrl;
    return AppConfig(
      apiBaseUrl: effective.replaceAll(RegExp(r'/+$'), ''),
      googleMapsApiKey: rawMapsKey.trim(),
      paymentCallbackUrl: rawCallbackUrl.trim(),
    );
  }
}

final appConfigProvider = Provider<AppConfig>((ref) {
  return AppConfig.fromEnvironment();
});
