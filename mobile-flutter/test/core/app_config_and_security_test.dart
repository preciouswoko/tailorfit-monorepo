import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/network/tls_pinning.dart';

void main() {
  group('AppConfig release security validation', () {
    test('rejects missing API_BASE_URL in release mode', () {
      expect(
        () => AppConfig.fromValues(
          rawApiBaseUrl: '',
          isReleaseMode: true,
          isAndroid: true,
          isWeb: false,
        ),
        throwsStateError,
      );
    });

    test('rejects plain http:// API_BASE_URL in release mode', () {
      expect(
        () => AppConfig.fromValues(
          rawApiBaseUrl: 'http://api.tailorfit.ng',
          isReleaseMode: true,
          isAndroid: true,
          isWeb: false,
        ),
        throwsStateError,
      );
    });

    test('rejects plain http:// PAYMENT_CALLBACK_URL in release mode', () {
      expect(
        () => AppConfig.fromValues(
          rawApiBaseUrl: 'https://api.tailorfit.ng',
          rawCallbackUrl: 'http://api.tailorfit.ng/payments/callback',
          isReleaseMode: true,
          isAndroid: false,
          isWeb: false,
        ),
        throwsStateError,
      );
    });

    test('accepts https:// URLs and trims trailing slashes in release mode',
        () {
      final config = AppConfig.fromValues(
        rawApiBaseUrl: 'https://api.tailorfit.ng///',
        rawCallbackUrl: 'https://api.tailorfit.ng/paystack/callback',
        rawMapsKey: '  maps-key  ',
        isReleaseMode: true,
        isAndroid: true,
        isWeb: false,
      );
      expect(config.apiBaseUrl, 'https://api.tailorfit.ng');
      expect(
        config.paymentCallbackUrl,
        'https://api.tailorfit.ng/paystack/callback',
      );
      expect(config.googleMapsApiKey, 'maps-key');
    });

    test('falls back to local dev hosts in debug mode', () {
      final androidDebug = AppConfig.fromValues(
        rawApiBaseUrl: '',
        isReleaseMode: false,
        isAndroid: true,
        isWeb: false,
      );
      expect(androidDebug.apiBaseUrl, 'http://10.0.2.2');

      final iosDebug = AppConfig.fromValues(
        rawApiBaseUrl: '',
        isReleaseMode: false,
        isAndroid: false,
        isWeb: false,
      );
      expect(iosDebug.apiBaseUrl, 'http://localhost');
    });

    test('parses, normalizes, and validates API_CERT_SHA256_PINS', () {
      const pinA =
          'BA:78:16:BF:8F:01:CF:EA:41:41:40:DE:5D:AE:22:23:B0:03:61:A3:96:17:7A:9C:B4:10:FF:61:F2:00:15:AD';
      const pinB =
          'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';

      final pins = AppConfig.parseCertPins('$pinA, $pinB; $pinA');
      expect(pins, [
        'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad',
        pinB,
      ]);

      expect(() => AppConfig.parseCertPins('not-a-valid-pin'), throwsStateError);
    });
  });

  group('TLS SHA-256 certificate pinning', () {
    test('sha256Hex matches FIPS 180-4 standard test vectors', () {
      expect(
        sha256Hex(const []),
        'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
      );
      expect(
        sha256Hex(utf8.encode('abc')),
        'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad',
      );
      expect(
        sha256Hex(
          utf8.encode(
            'abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq',
          ),
        ),
        '248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1',
      );
    });

    test('accepts matching host and pinned DER bytes, rejects mismatches', () {
      final der = utf8.encode('abc');
      const pin =
          'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad';

      expect(
        verifyPinnedCertificate(
          host: 'API.TailorFit.ng',
          expectedHost: 'api.tailorfit.ng',
          certDerBytes: der,
          pinnedSha256Hex: const {pin},
        ),
        isTrue,
      );

      // Wrong host rejected even with matching cert pin.
      expect(
        verifyPinnedCertificate(
          host: 'evil.example',
          expectedHost: 'api.tailorfit.ng',
          certDerBytes: der,
          pinnedSha256Hex: const {pin},
        ),
        isFalse,
      );

      // Unpinned cert rejected on right host.
      expect(
        verifyPinnedCertificate(
          host: 'api.tailorfit.ng',
          expectedHost: 'api.tailorfit.ng',
          certDerBytes: utf8.encode('mitm-cert'),
          pinnedSha256Hex: const {pin},
        ),
        isFalse,
      );
    });
  });
}
