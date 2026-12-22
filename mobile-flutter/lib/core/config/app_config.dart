import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Environment configuration injected via `--dart-define`.
class AppConfig {
  final String apiBaseUrl;
  final String googleMapsApiKey;
  final String paymentCallbackUrl;

  /// Optional SHA-256 DER fingerprints (lowercase 64-char hex) for TLS
  /// certificate pinning of [apiBaseUrl], injected via
  /// `--dart-define=API_CERT_SHA256_PINS=<pin1>,<backupPin2>`.
  final List<String> apiCertSha256Pins;
  final Duration connectTimeout;
  final Duration receiveTimeout;

  const AppConfig({
    required this.apiBaseUrl,
    this.googleMapsApiKey = '',
    this.paymentCallbackUrl = '',
    this.apiCertSha256Pins = const [],
    this.connectTimeout = const Duration(seconds: 45),
    this.receiveTimeout = const Duration(seconds: 60),
  });

  bool get hasGoogleMapsApiKey => googleMapsApiKey.trim().isNotEmpty;
  bool get hasCertificatePins => apiCertSha256Pins.isNotEmpty;

  static final RegExp _sha256HexPattern = RegExp(r'^[0-9a-f]{64}$');

  /// Parses comma-, semicolon-, or whitespace-separated SHA-256 hex certificate
  /// fingerprints (with optional `:` separators). Throws [StateError] if any
  /// entry is malformed.
  static List<String> parseCertPins(String raw) {
    final trimmed = raw.trim();
    if (trimmed.isEmpty) return const [];
    final tokens = trimmed
        .split(RegExp(r'[,;\s]+'))
        .map((s) => s.replaceAll(':', '').trim().toLowerCase())
        .where((s) => s.isNotEmpty)
        .toList();
    for (final pin in tokens) {
      if (!_sha256HexPattern.hasMatch(pin)) {
        throw StateError(
          'Invalid API_CERT_SHA256_PINS entry: expected 64 hex characters.',
        );
      }
    }
    return List.unmodifiable(tokens.toSet().toList());
  }

  static bool _isValidHttpsUrl(String value) {
    final uri = Uri.tryParse(value);
    return uri != null &&
        uri.scheme == 'https' &&
        uri.host.trim().isNotEmpty;
  }

  /// Pure factory so release/debug validation can be unit tested directly.
  factory AppConfig.fromValues({
    required String rawApiBaseUrl,
    String rawMapsKey = '',
    String rawCallbackUrl = '',
    String rawCertPins = '',
    required bool isReleaseMode,
    required bool isAndroid,
    required bool isWeb,
  }) {
    final trimmedUrl = rawApiBaseUrl.trim();
    final trimmedCallback = rawCallbackUrl.trim();
    final pins = parseCertPins(rawCertPins);

    if (isReleaseMode) {
      if (trimmedUrl.isEmpty || !_isValidHttpsUrl(trimmedUrl)) {
        throw StateError(
          'Release builds require an https:// API_BASE_URL passed via --dart-define.',
        );
      }
      if (trimmedCallback.isNotEmpty && !_isValidHttpsUrl(trimmedCallback)) {
        throw StateError(
          'Release builds require PAYMENT_CALLBACK_URL to use https://.',
        );
      }
    }

    final fallbackUrl =
        (!isWeb && isAndroid) ? 'http://10.0.2.2' : 'http://localhost';
    final effective = trimmedUrl.isNotEmpty ? trimmedUrl : fallbackUrl;
    return AppConfig(
      apiBaseUrl: effective.replaceAll(RegExp(r'/+$'), ''),
      googleMapsApiKey: rawMapsKey.trim(),
      paymentCallbackUrl: trimmedCallback,
      apiCertSha256Pins: pins,
    );
  }

  factory AppConfig.fromEnvironment() {
    const rawUrl = String.fromEnvironment('API_BASE_URL');
    const rawMapsKey = String.fromEnvironment('GOOGLE_MAPS_API_KEY');
    const rawCallbackUrl = String.fromEnvironment('PAYMENT_CALLBACK_URL');
    const rawCertPins = String.fromEnvironment('API_CERT_SHA256_PINS');
    return AppConfig.fromValues(
      rawApiBaseUrl: rawUrl,
      rawMapsKey: rawMapsKey,
      rawCallbackUrl: rawCallbackUrl,
      rawCertPins: rawCertPins,
      isReleaseMode: kReleaseMode,
      isAndroid: defaultTargetPlatform == TargetPlatform.android,
      isWeb: kIsWeb,
    );
  }
}

final appConfigProvider = Provider<AppConfig>((ref) {
  return AppConfig.fromEnvironment();
});
