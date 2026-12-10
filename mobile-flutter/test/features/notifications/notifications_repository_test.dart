import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/notifications/data/datasources/notifications_remote_datasource.dart';
import 'package:tailorfit_mobile/features/notifications/data/repositories/notifications_repository_impl.dart';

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
  test('lists, marks one and marks all read on the documented paths', () async {
    final calls = <String>[];
    final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
    dio.httpClientAdapter = _FakeAdapter((options) async {
      calls.add('${options.method} ${options.path}');
      if (options.method == 'GET' && options.path == '/api/notifications/me') {
        return _json(200, [
          {
            'id': 'n-1',
            'userId': 'u-1',
            'targetRole': 'Customer',
            'title': 'Order update',
            'body': 'Your order is on the way.',
            'read': false,
            'createdAtUtc': '2026-12-08T09:30:00Z',
          },
          {
            'id': 'n-2',
            'userId': null,
            'targetRole': 'All',
            'title': 'Season greetings',
            'body': 'From all of us.',
            'read': true,
            'createdAtUtc': '2026-12-07T08:00:00Z',
          },
        ]);
      }
      if (options.path == '/api/notifications/n-1/read') {
        return ResponseBody.fromString('', 204);
      }
      if (options.path == '/api/notifications/me/read-all') {
        return _json(200, {'marked': 2});
      }
      throw StateError('Unexpected call ${options.method} ${options.path}');
    });

    final repository =
        NotificationsRepositoryImpl(NotificationsRemoteDatasource(dio));

    final items = await repository.listMine();
    expect(items, hasLength(2));
    expect(items.first.id, 'n-1');
    expect(items.first.title, 'Order update');
    expect(items.first.isDirect, isTrue);
    expect(items.first.read, isFalse);
    expect(items.first.createdAtUtc, DateTime.utc(2026, 12, 8, 9, 30));
    expect(items.last.isDirect, isFalse);

    await repository.markRead('n-1');
    expect(await repository.markAllRead(), 2);

    expect(calls, [
      'GET /api/notifications/me',
      'POST /api/notifications/n-1/read',
      'POST /api/notifications/me/read-all',
    ]);
  });
}
