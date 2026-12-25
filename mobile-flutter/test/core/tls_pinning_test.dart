import 'dart:convert';
import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/network/tls_pinning.dart';

/// A throwaway issuer and a localhost certificate it signed, so no key lives in
/// the repository.
void _createCertificates(String dir) {
  File('$dir/san.ext').writeAsStringSync(
    'subjectAltName=DNS:localhost\nbasicConstraints=CA:FALSE\n',
  );
  void openssl(String arguments) {
    final result =
        Process.runSync('openssl', arguments.split(' '), workingDirectory: dir);
    if (result.exitCode != 0) throw StateError('openssl: ${result.stderr}');
  }

  openssl('req -x509 -newkey rsa:2048 -nodes -keyout ca.key -out ca.pem '
      '-days 2 -subj /CN=Test-CA');
  openssl('req -newkey rsa:2048 -nodes -keyout server.key -out server.csr '
      '-subj /CN=localhost');
  openssl('x509 -req -in server.csr -CA ca.pem -CAkey ca.key -CAcreateserial '
      '-days 2 -extfile san.ext -out server.pem');
  File('$dir/chain.pem').writeAsStringSync(
    File('$dir/server.pem').readAsStringSync() +
        File('$dir/ca.pem').readAsStringSync(),
  );
}

String _pinOf(String pemPath) {
  final body = File(pemPath)
      .readAsLinesSync()
      .where((line) => !line.startsWith('-----'))
      .join();
  return sha256Hex(base64.decode(body));
}

bool _hasOpenssl() {
  try {
    return Process.runSync('openssl', ['version']).exitCode == 0;
  } on ProcessException {
    return false;
  }
}

void main() {
  // CI always runs these; a developer machine without openssl may not be able to.
  if (!Platform.environment.containsKey('CI') && !_hasOpenssl()) {
    test('TLS pinning', () {}, skip: 'needs the openssl command');
    return;
  }

  late Directory dir;
  late HttpServer server;
  var requests = 0;

  setUpAll(() {
    dir = Directory.systemTemp.createTempSync('tls_pinning_test');
    _createCertificates(dir.path);
  });

  tearDownAll(() => dir.deleteSync(recursive: true));

  setUp(() async {
    requests = 0;
    final context = SecurityContext()
      ..useCertificateChain('${dir.path}/chain.pem')
      ..usePrivateKey('${dir.path}/server.key');
    server = await HttpServer.bindSecure('localhost', 0, context);
    server.listen((request) {
      requests++;
      request.response
        ..write('ok')
        ..close();
    });
  });

  tearDown(() => server.close(force: true));

  Future<Response<String>> call({
    required List<String> pins,
    bool trustIssuer = true,
    String host = 'localhost',
  }) {
    final url = 'https://localhost:${server.port}';
    final dio = Dio();
    addTearDown(() => dio.close(force: true));
    configureTlsPinning(
      dio,
      AppConfig.fromValues(
        rawApiBaseUrl: host == 'localhost' ? url : 'https://$host',
        rawCertPins: pins.join(','),
        isReleaseMode: false,
        isAndroid: true,
        isWeb: false,
      ),
      trust: trustIssuer
          ? (SecurityContext()..setTrustedCertificates('${dir.path}/ca.pem'))
          : null,
    );
    return dio.get<String>(url);
  }

  test("connects when the server's own certificate is pinned", () async {
    final response = await call(pins: [_pinOf('${dir.path}/server.pem')]);
    expect(response.data, 'ok');
  });

  test('sends nothing to a server whose certificate is not pinned', () async {
    await expectLater(call(pins: ['a' * 64]), throwsA(isA<DioException>()));
    expect(requests, 0);
  });

  test("the issuer's fingerprint is not enough", () async {
    await expectLater(call(pins: [_pinOf('${dir.path}/ca.pem')]),
        throwsA(isA<DioException>()));
    expect(requests, 0);
  });

  test('a pinned certificate still needs a trusted issuer', () async {
    await expectLater(
      call(pins: [_pinOf('${dir.path}/server.pem')], trustIssuer: false),
      throwsA(isA<DioException>()),
    );
    expect(requests, 0);
  });

  test('refuses another host than the API', () async {
    await expectLater(
      call(pins: [_pinOf('${dir.path}/server.pem')], host: 'api.tailorfit.ng'),
      throwsA(isA<DioException>()),
    );
    expect(requests, 0);
  });
}
