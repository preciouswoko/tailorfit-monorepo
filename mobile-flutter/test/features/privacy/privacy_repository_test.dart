import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/privacy/data/datasources/privacy_remote_datasource.dart';
import 'package:tailorfit_mobile/features/privacy/data/repositories/privacy_repository_impl.dart';

typedef _Handler = Future<ResponseBody> Function(RequestOptions options);

class _FakeAdapter implements HttpClientAdapter {
  final _Handler handler;
  _FakeAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) =>
      handler(options);

  @override
  void close({bool force = false}) {}
}

ResponseBody _json(int statusCode, Object body) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

void main() {
  test('reads consents from /api/users/me and deletes the purpose path',
      () async {
    final calls = <String>[];
    final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
    dio.httpClientAdapter = _FakeAdapter((options) async {
      calls.add('${options.method} ${options.path}');
      if (options.method == 'GET' && options.path == '/api/users/me') {
        return _json(200, {
          'userId': 'u-1',
          'email': 'customer@tailorfit.test',
          'fullName': 'Ada',
          'role': 'Customer',
          'createdAtUtc': '2026-01-01T00:00:00Z',
          'consents': [
            {
              'purpose': 'BodyScanProcessing',
              'policyVersion': '2026-12-03',
              'grantedAtUtc': '2026-12-03T10:00:00Z',
            },
          ],
        });
      }
      if (options.method == 'DELETE' &&
          options.path == '/api/users/me/consents/BodyScanProcessing') {
        return ResponseBody.fromString('', 204);
      }
      throw StateError('Unexpected call ${options.method} ${options.path}');
    });

    final repository =
        PrivacyRepositoryImpl(PrivacyRemoteDatasource(dio));

    final consents = await repository.getConsents();
    expect(consents, hasLength(1));
    expect(consents.single.purpose, 'BodyScanProcessing');
    expect(consents.single.policyVersion, '2026-12-03');
    expect(consents.single.grantedAtUtc, DateTime.utc(2026, 12, 3, 10));

    await repository.withdrawConsent('BodyScanProcessing');

    expect(calls, [
      'GET /api/users/me',
      'DELETE /api/users/me/consents/BodyScanProcessing',
    ]);
  });
}
