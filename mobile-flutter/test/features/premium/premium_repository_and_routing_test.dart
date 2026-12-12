import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/network/dio_error_mapper.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/premium/data/datasources/premium_remote_datasource.dart';
import 'package:tailorfit_mobile/features/premium/data/repositories/premium_repository_impl.dart';
import 'package:tailorfit_mobile/features/premium/domain/entities/premium_entities.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';

class _StubAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions options) handler;

  _StubAdapter(this.handler);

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

ResponseBody _jsonResponse(Map<String, dynamic> body, {int statusCode = 200}) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

void main() {
  group('PremiumRepositoryImpl', () {
    test('GET /api/subscriptions/me parses PremiumSubscription', () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          expect(options.method, 'GET');
          expect(options.path, '/api/subscriptions/me');
          return _jsonResponse({
            'isPremium': true,
            'status': 'Active',
            'premiumUntilUtc': '2027-01-12T10:00:00Z',
            'renewsAtUtc': '2027-01-12T10:00:00Z',
            'available': true,
            'priceMinor': 250000,
            'currency': 'NGN',
            'freeScansPerMonth': 3,
            'canCancel': true,
            'hasPendingCheckout': false,
          });
        });

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      final sub = await repo.getMySubscription();

      expect(sub.isPremium, isTrue);
      expect(sub.status, PremiumStatus.active);
      expect(sub.premiumUntilUtc, DateTime.utc(2027, 1, 12, 10));
      expect(sub.renewsAtUtc, DateTime.utc(2027, 1, 12, 10));
      expect(sub.available, isTrue);
      expect(sub.priceMinor, 250000);
      expect(sub.currency, 'NGN');
      expect(sub.freeScansPerMonth, 3);
      expect(sub.canCancel, isTrue);
      expect(sub.hasPendingCheckout, isFalse);
    });

    test('POST /api/subscriptions/me/checkout parses 201 and maps 409 & 503',
        () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          expect(options.method, 'POST');
          expect(options.path, '/api/subscriptions/me/checkout');
          return _jsonResponse(
            {
              'reference': 'SUB-REF-1',
              'authorizationUrl': 'https://checkout.paystack.com/sub-1',
              'accessCode': 'acc_123',
              'amountMinor': 250000,
              'currency': 'NGN',
            },
            statusCode: 201,
          );
        });

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      final checkout = await repo.startCheckout();
      expect(checkout.reference, 'SUB-REF-1');
      expect(checkout.authorizationUrl, 'https://checkout.paystack.com/sub-1');
      expect(checkout.accessCode, 'acc_123');
      expect(checkout.amountMinor, 250000);

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse(
          {'error': 'Already Premium with renewal on.'},
          statusCode: 409,
        ),
      );
      await expectLater(
        repo.startCheckout(),
        throwsA(
          isA<ConflictFailure>().having(
            (e) => e.message,
            'message',
            'Already Premium with renewal on.',
          ),
        ),
      );

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse(
          {'error': 'Payments are off.'},
          statusCode: 503,
        ),
      );
      await expectLater(
        repo.startCheckout(),
        throwsA(
          isA<ServerFailure>().having((e) => e.statusCode, 'statusCode', 503),
        ),
      );
    });

    test('POST /api/subscriptions/me/cancel parses updated status & maps 409',
        () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          expect(options.method, 'POST');
          expect(options.path, '/api/subscriptions/me/cancel');
          return _jsonResponse({
            'isPremium': true,
            'status': 'NonRenewing',
            'premiumUntilUtc': '2027-01-12T10:00:00Z',
            'renewsAtUtc': null,
            'available': true,
            'priceMinor': 250000,
            'currency': 'NGN',
            'freeScansPerMonth': 3,
            'canCancel': false,
            'hasPendingCheckout': false,
          });
        });

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      final updated = await repo.cancelRenewal();
      expect(updated.status, PremiumStatus.nonRenewing);
      expect(updated.canCancel, isFalse);
      expect(updated.renewsAtUtc, isNull);

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse(
          {'error': 'Renewal is not on.'},
          statusCode: 409,
        ),
      );
      await expectLater(repo.cancelRenewal(), throwsA(isA<ConflictFailure>()));
    });

    test('GET /api/subscriptions/me/manage-link parses url & maps 409',
        () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          expect(options.method, 'GET');
          expect(options.path, '/api/subscriptions/me/manage-link');
          return _jsonResponse({'url': 'https://paystack.com/manage/abc'});
        });

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      final link = await repo.getManageLink();
      expect(link.url, 'https://paystack.com/manage/abc');

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse(
          {'error': 'No Paystack subscription yet.'},
          statusCode: 409,
        ),
      );
      await expectLater(repo.getManageLink(), throwsA(isA<ConflictFailure>()));
    });

    test('GET /api/scans/me/quota parses free and unlimited Premium quotas',
        () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          expect(options.method, 'GET');
          expect(options.path, '/api/scans/me/quota');
          return _jsonResponse({
            'isPremium': false,
            'freeScansPerMonth': 3,
            'extraScansThisMonth': 1,
            'usedThisMonth': 2,
            'remaining': 2,
            'resetsAtUtc': '2027-01-01T00:00:00Z',
          });
        });

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      final freeQuota = await repo.getMyScanQuota();
      expect(freeQuota.isPremium, isFalse);
      expect(freeQuota.totalAllowanceThisMonth, 4);
      expect(freeQuota.remaining, 2);
      expect(freeQuota.isUnlimited, isFalse);
      expect(freeQuota.isExhausted, isFalse);

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse({
          'isPremium': true,
          'freeScansPerMonth': 3,
          'extraScansThisMonth': 0,
          'usedThisMonth': 9,
          'remaining': null,
          'resetsAtUtc': '2027-01-01T00:00:00Z',
        }),
      );
      final premiumQuota = await repo.getMyScanQuota();
      expect(premiumQuota.isPremium, isTrue);
      expect(premiumQuota.remaining, isNull);
      expect(premiumQuota.isUnlimited, isTrue);
      expect(premiumQuota.isExhausted, isFalse);
    });

    test('GET /api/scans/me/quota surfaces failure when resetsAtUtc is missing',
        () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter(
          (_) async => _jsonResponse({
            'isPremium': false,
            'freeScansPerMonth': 3,
            'extraScansThisMonth': 0,
            'usedThisMonth': 1,
            'remaining': 2,
          }),
        );

      final repo = PremiumRepositoryImpl(PremiumRemoteDatasource(dio));
      await expectLater(repo.getMyScanQuota(), throwsA(isA<UnknownFailure>()));

      dio.httpClientAdapter = _StubAdapter(
        (_) async => _jsonResponse({
          'isPremium': false,
          'freeScansPerMonth': 3,
          'extraScansThisMonth': 0,
          'usedThisMonth': 1,
          'remaining': 2,
          'resetsAtUtc': 'not-a-date',
        }),
      );
      await expectLater(repo.getMyScanQuota(), throwsA(isA<UnknownFailure>()));
    });

    test('DioErrorMapper maps 402 from POST /api/scans to PaymentRequiredFailure',
        () {
      final err = DioException(
        requestOptions: RequestOptions(path: '/api/scans'),
        response: Response<Map<String, dynamic>>(
          requestOptions: RequestOptions(path: '/api/scans'),
          statusCode: 402,
          data: {'error': 'Monthly free scans used up.'},
        ),
        type: DioExceptionType.badResponse,
      );
      final mapped = DioErrorMapper.map(err);
      expect(mapped, isA<PaymentRequiredFailure>());
      expect(mapped.statusCode, 402);
      expect(mapped.message, 'Monthly free scans used up.');
    });
  });

  group('NotificationRouteResolver Premium routing', () {
    test('routes Welcome to TailorFit Premium only for Customer role', () {
      expect(
        NotificationRouteResolver.routeForTitle(
          'Welcome to TailorFit Premium',
          UserRole.customer,
        ),
        '/customer/premium',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Welcome to TailorFit Premium',
          UserRole.tailor,
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Welcome to TailorFit Premium',
          UserRole.rider,
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Welcome to TailorFit Premium',
          null,
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.isCustomerPremiumRefreshTitle(
          'Welcome to TailorFit Premium',
          UserRole.customer,
        ),
        isTrue,
      );
      expect(
        NotificationRouteResolver.isCustomerPremiumRefreshTitle(
          'Welcome to TailorFit Premium',
          UserRole.tailor,
        ),
        isFalse,
      );
    });
  });
}
