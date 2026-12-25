import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:dio/io.dart';
import 'package:flutter/foundation.dart';

import '../config/app_config.dart';

/// Attaches SHA-256 certificate pinning to [dio] when
/// [AppConfig.apiCertSha256Pins] is configured at build time.
///
/// A connection needs both: the usual checks (trusted issuer, host name, dates)
/// and a server certificate whose DER fingerprint is pinned. The pin is checked
/// before anything is sent, so a token never reaches a server that fails it.
///
/// [HttpClient.badCertificateCallback] can't do this: it is given the
/// certificate that failed validation, usually the issuer's, not the server's.
void configureTlsPinning(
  Dio dio,
  AppConfig config, {
  @visibleForTesting SecurityContext? trust,
}) {
  if (kIsWeb || !config.hasCertificatePins) return;
  final expectedHost = Uri.tryParse(config.apiBaseUrl)?.host.toLowerCase();
  if (expectedHost == null || expectedHost.isEmpty) return;
  final pins = config.apiCertSha256Pins.toSet();

  dio.httpClientAdapter = IOHttpClientAdapter(
    createHttpClient: () => HttpClient()
      // Through a proxy, HttpClient would do the TLS handshake itself, unpinned.
      ..findProxy = ((_) => 'DIRECT')
      ..connectionFactory =
          (uri, _, __) => _connectPinned(uri, expectedHost, pins, trust),
  );
}

Future<ConnectionTask<Socket>> _connectPinned(
  Uri uri,
  String expectedHost,
  Set<String> pins,
  SecurityContext? trust,
) async {
  if (!uri.isScheme('https')) {
    throw const TlsException('Certificate pinning needs https.');
  }
  final task =
      await SecureSocket.startConnect(uri.host, uri.port, context: trust);
  final verified = task.socket.then<Socket>((socket) {
    final cert = socket.peerCertificate;
    final pinned = cert != null &&
        verifyPinnedCertificate(
          host: uri.host,
          expectedHost: expectedHost,
          certDerBytes: cert.der,
          pinnedSha256Hex: pins,
        );
    if (pinned) return socket;
    socket.destroy();
    throw const HandshakeException('The server certificate is not pinned.');
  });
  return ConnectionTask.fromSocket(verified, task.cancel);
}

/// Verifies that [host] matches [expectedHost] and the SHA-256 digest of
/// [certDerBytes] matches one of [pinnedSha256Hex].
bool verifyPinnedCertificate({
  required String host,
  required String expectedHost,
  required List<int> certDerBytes,
  required Set<String> pinnedSha256Hex,
}) {
  if (pinnedSha256Hex.isEmpty) return false;
  if (host.trim().toLowerCase() != expectedHost.trim().toLowerCase()) {
    return false;
  }
  final fingerprint = sha256Hex(certDerBytes);
  return pinnedSha256Hex.contains(fingerprint);
}

/// Self-contained FIPS 180-4 SHA-256 digest returned as 64 lowercase hex chars.
String sha256Hex(List<int> input) {
  const k = <int>[
    0x428a2f98,
    0x71374491,
    0xb5c0fbcf,
    0xe9b5dba5,
    0x3956c25b,
    0x59f111f1,
    0x923f82a4,
    0xab1c5ed5,
    0xd807aa98,
    0x12835b01,
    0x243185be,
    0x550c7dc3,
    0x72be5d74,
    0x80deb1fe,
    0x9bdc06a7,
    0xc19bf174,
    0xe49b69c1,
    0xefbe4786,
    0x0fc19dc6,
    0x240ca1cc,
    0x2de92c6f,
    0x4a7484aa,
    0x5cb0a9dc,
    0x76f988da,
    0x983e5152,
    0xa831c66d,
    0xb00327c8,
    0xbf597fc7,
    0xc6e00bf3,
    0xd5a79147,
    0x06ca6351,
    0x14292967,
    0x27b70a85,
    0x2e1b2138,
    0x4d2c6dfc,
    0x53380d13,
    0x650a7354,
    0x766a0abb,
    0x81c2c92e,
    0x92722c85,
    0xa2bfe8a1,
    0xa81a664b,
    0xc24b8b70,
    0xc76c51a3,
    0xd192e819,
    0xd6990624,
    0xf40e3585,
    0x106aa070,
    0x19a4c116,
    0x1e376c08,
    0x2748774c,
    0x34b0bcb5,
    0x391c0cb3,
    0x4ed8aa4a,
    0x5b9cca4f,
    0x682e6ff3,
    0x748f82ee,
    0x78a5636f,
    0x84c87814,
    0x8cc70208,
    0x90befffa,
    0xa4506ceb,
    0xbef9a3f7,
    0xc67178f2,
  ];

  var h0 = 0x6a09e667;
  var h1 = 0xbb67ae85;
  var h2 = 0x3c6ef372;
  var h3 = 0xa54ff53a;
  var h4 = 0x510e527f;
  var h5 = 0x9b05688c;
  var h6 = 0x1f83d9ab;
  var h7 = 0x5be0cd19;

  final bitLen = input.length * 8;
  final paddedLen = ((input.length + 9 + 63) ~/ 64) * 64;
  final padded = Uint8List(paddedLen);
  for (var i = 0; i < input.length; i++) {
    padded[i] = input[i] & 0xff;
  }
  padded[input.length] = 0x80;
  final view = ByteData.view(padded.buffer);
  view.setUint32(paddedLen - 8, (bitLen ~/ 0x100000000) & 0xffffffff);
  view.setUint32(paddedLen - 4, bitLen & 0xffffffff);

  final w = Uint32List(64);
  int rotr(int x, int n) => ((x >>> n) | (x << (32 - n))) & 0xffffffff;

  for (var offset = 0; offset < paddedLen; offset += 64) {
    for (var i = 0; i < 16; i++) {
      w[i] = view.getUint32(offset + i * 4);
    }
    for (var i = 16; i < 64; i++) {
      final s0 = rotr(w[i - 15], 7) ^ rotr(w[i - 15], 18) ^ (w[i - 15] >>> 3);
      final s1 = rotr(w[i - 2], 17) ^ rotr(w[i - 2], 19) ^ (w[i - 2] >>> 10);
      w[i] = (w[i - 16] + s0 + w[i - 7] + s1) & 0xffffffff;
    }

    var a = h0;
    var b = h1;
    var c = h2;
    var d = h3;
    var e = h4;
    var f = h5;
    var g = h6;
    var h = h7;

    for (var i = 0; i < 64; i++) {
      final s1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25);
      final ch = (e & f) ^ ((~e & 0xffffffff) & g);
      final temp1 = (h + s1 + ch + k[i] + w[i]) & 0xffffffff;
      final s0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22);
      final maj = (a & b) ^ (a & c) ^ (b & c);
      final temp2 = (s0 + maj) & 0xffffffff;

      h = g;
      g = f;
      f = e;
      e = (d + temp1) & 0xffffffff;
      d = c;
      c = b;
      b = a;
      a = (temp1 + temp2) & 0xffffffff;
    }

    h0 = (h0 + a) & 0xffffffff;
    h1 = (h1 + b) & 0xffffffff;
    h2 = (h2 + c) & 0xffffffff;
    h3 = (h3 + d) & 0xffffffff;
    h4 = (h4 + e) & 0xffffffff;
    h5 = (h5 + f) & 0xffffffff;
    h6 = (h6 + g) & 0xffffffff;
    h7 = (h7 + h) & 0xffffffff;
  }

  String hex32(int v) => v.toRadixString(16).padLeft(8, '0');
  return '${hex32(h0)}${hex32(h1)}${hex32(h2)}${hex32(h3)}'
      '${hex32(h4)}${hex32(h5)}${hex32(h6)}${hex32(h7)}';
}
