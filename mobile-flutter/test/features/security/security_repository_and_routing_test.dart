import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/network/dio_error_mapper.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/security/data/datasources/security_remote_datasource.dart';
import 'package:tailorfit_mobile/features/security/data/repositories/security_repository_impl.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';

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
  group('SecurityRepositoryImpl', () {
    test('calls devices, delete device, events, and sign-out-everywhere',
        () async {
      final calls = <String>[];
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        calls.add('${options.method} ${options.path}');
        if (options.path == '/api/security/me/devices') {
          return _json(200, [
            {
              'id': 'dev-1',
              'label': 'Android app',
              'firstSeenAtUtc': '2026-12-01T08:00:00Z',
              'lastSeenAtUtc': '2026-12-06T08:00:00Z',
              'lastIpAddress': '102.89.1.2',
              'lastCountry': 'NG',
              'isCurrent': true,
            },
          ]);
        }
        if (options.path == '/api/security/me/events') {
          return _json(200, {
            'items': [
              {
                'id': 'ev-1',
                'userId': 'u-1',
                'type': 'NewDevice',
                'createdAtUtc': '2026-12-06T08:00:00Z',
                'country': 'NG',
                'deviceLabel': 'iOS app',
              },
            ],
            'page': 1,
            'pageSize': 20,
            'total': 1,
          });
        }
        return ResponseBody.fromString('', 204);
      });

      final repo = SecurityRepositoryImpl(SecurityRemoteDatasource(dio));
      final devices = await repo.getDevices();
      expect(devices, hasLength(1));
      expect(devices.first.label, 'Android app');
      expect(devices.first.isCurrent, isTrue);

      await repo.removeDevice('dev-1');
      final events = await repo.getEvents();
      expect(events.items.first.displayTitle, 'New device signed in');

      await repo.signOutEverywhere();

      expect(calls, [
        'GET /api/security/me/devices',
        'DELETE /api/security/me/devices/dev-1',
        'GET /api/security/me/events',
        'POST /api/security/me/sign-out-everywhere',
      ]);
    });
  });

  group('NotificationRouteResolver', () {
    test('routes security and measurement titles across roles', () {
      for (final role in [
        UserRole.customer,
        UserRole.tailor,
        UserRole.rider,
      ]) {
        for (final title in [
          'New device signed in',
          'Unusual sign-in location',
          'Someone is trying to sign in to your account',
          'Your TailorFit account is dormant',
        ]) {
          expect(
            NotificationRouteResolver.routeForTitle(title, role),
            '/profile/security',
          );
        }
        expect(
          NotificationRouteResolver.routeForTitle(
            'Time to update your measurements',
            role,
          ),
          '/customer/measure',
        );
      }
      expect(
        NotificationRouteResolver.routeForTitle('Order ready', UserRole.tailor),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(null, UserRole.customer),
        isNull,
      );
    });
  });

  group('DioErrorMapper', () {
    test('maps HTTP 404 to NotFoundFailure rather than ValidationFailure', () {
      final err = DioException(
        requestOptions: RequestOptions(path: '/api/security/me/devices/x'),
        response: Response(
          requestOptions: RequestOptions(path: '/api/security/me/devices/x'),
          statusCode: 404,
          data: {'error': 'Device not found.'},
        ),
        type: DioExceptionType.badResponse,
      );
      final mapped = DioErrorMapper.map(err);
      expect(mapped, isA<NotFoundFailure>());
      expect(mapped.statusCode, 404);
      expect(mapped.message, 'Device not found.');
    });
  });
}
