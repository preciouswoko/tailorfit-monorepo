import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/checkout/data/datasources/checkout_remote_datasource.dart';
import 'package:tailorfit_mobile/features/checkout/data/repositories/checkout_repository_impl.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/maps_platform_bridge.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/place_order_request_builder.dart';
import 'package:tailorfit_mobile/features/customer_orders/data/datasources/customer_orders_remote_datasource.dart';
import 'package:tailorfit_mobile/features/customer_orders/data/repositories/customer_orders_repository_impl.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/widgets/paystack_webview_page.dart';
import 'package:tailorfit_mobile/features/notifications/data/models/notification_models.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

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

ResponseBody _jsonResponse(Object body, {int statusCode = 200}) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

OrderAddress _sampleAddress({bool withCoords = true}) => OrderAddress(
      line: '18 Berkley Street',
      city: 'Lagos',
      region: 'Lagos',
      countryCode: 'ng',
      phoneNumber: '+2348012345678',
      directions: 'Yellow gate',
      latitude: withCoords ? 6.4791 : null,
      longitude: withCoords ? 3.3821 : null,
    );

void main() {
  group('PlaceOrderRequestBuilder', () {
    test(
        'builds valid Delivery payload with normalized country and trimmed note',
        () {
      final request = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: 'des-1',
        measurementVersionId: 'ver-1',
        deliveryMethod: DeliveryMethod.delivery,
        deliveryAddress: _sampleAddress(),
        samePickupAsDelivery: true,
        express: true,
        notes: '  Slim fit sleeves  ',
        acceptCancellationTerms: true,
      );

      final json = request.toJson();
      expect(json['designId'], 'des-1');
      expect(json['measurementVersionId'], 'ver-1');
      expect(json['deliveryMethod'], 'Delivery');
      expect(json['express'], isTrue);
      expect(json['notes'], 'Slim fit sleeves');
      expect(json['acceptCancellationTerms'], isTrue);
      expect((json['deliveryAddress'] as Map)['countryCode'], 'NG');
      expect(json['materialPickupAddress'], isNotNull);
    });

    test('SelfPickup clears pickup address and forces express false', () {
      final request = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: 'des-1',
        measurementVersionId: 'ver-1',
        deliveryMethod: DeliveryMethod.selfPickup,
        deliveryAddress: _sampleAddress(withCoords: false),
        materialPickupAddress: _sampleAddress(),
        samePickupAsDelivery: false,
        express: true,
        notes: '   ',
        acceptCancellationTerms: true,
      );

      final json = request.toJson();
      expect(json['deliveryMethod'], 'SelfPickup');
      expect(json['materialPickupAddress'], isNull);
      expect(json['express'], isFalse);
      expect(json['notes'], isNull);
    });

    test(
        'rejects unticked terms, missing coordinates for Delivery, and >1000 notes',
        () {
      expect(
        () => PlaceOrderRequestBuilder.buildPlaceOrderRequest(
          designId: 'des-1',
          measurementVersionId: 'ver-1',
          deliveryMethod: DeliveryMethod.delivery,
          deliveryAddress: _sampleAddress(),
          samePickupAsDelivery: true,
          express: false,
          acceptCancellationTerms: false,
        ),
        throwsA(isA<ValidationFailure>()),
      );

      expect(
        () => PlaceOrderRequestBuilder.buildPlaceOrderRequest(
          designId: 'des-1',
          measurementVersionId: 'ver-1',
          deliveryMethod: DeliveryMethod.delivery,
          deliveryAddress: _sampleAddress(withCoords: false),
          samePickupAsDelivery: true,
          express: false,
          acceptCancellationTerms: true,
        ),
        throwsA(isA<ValidationFailure>()),
      );

      expect(
        () => PlaceOrderRequestBuilder.buildPlaceOrderRequest(
          designId: 'des-1',
          measurementVersionId: 'ver-1',
          deliveryMethod: DeliveryMethod.selfPickup,
          deliveryAddress: _sampleAddress(withCoords: false),
          samePickupAsDelivery: true,
          express: false,
          notes: 'a' * 1001,
          acceptCancellationTerms: true,
        ),
        throwsA(isA<ValidationFailure>()),
      );
    });

    test('buildQuoteRequest returns null until required fields are filled', () {
      expect(
        PlaceOrderRequestBuilder.buildQuoteRequest(
          designId: 'des-1',
          deliveryMethod: DeliveryMethod.delivery,
          deliveryAddress: _sampleAddress(withCoords: false),
          samePickupAsDelivery: true,
          express: false,
        ),
        isNull,
      );

      final ready = PlaceOrderRequestBuilder.buildQuoteRequest(
        designId: 'des-1',
        deliveryMethod: DeliveryMethod.selfPickup,
        deliveryAddress: _sampleAddress(withCoords: false),
        samePickupAsDelivery: true,
        express: true,
      );
      expect(ready, isNotNull);
      expect(ready!.express, isFalse);
      expect(ready.materialPickupAddress, isNull);
    });
  });

  group('CheckoutRepositoryImpl', () {
    test('parses quote, free trips, placeOrder, and maps 409 and 503 errors',
        () async {
      var placeAttempt = 0;
      Map<String, dynamic>? capturedPlaceBody;

      final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
      dio.httpClientAdapter = _StubAdapter((options) async {
        if (options.path == '/api/orders/quote') {
          return _jsonResponse({
            'lines': [
              {'kind': 'Garment', 'amountMinor': 4500000, 'taxMinor': 314000},
              {'kind': 'Delivery', 'amountMinor': 350000, 'taxMinor': 24400},
              {'kind': 'ServiceFee', 'amountMinor': 250000, 'taxMinor': 17400},
              {'kind': 'DeliveryExtras', 'amountMinor': 100000, 'taxMinor': 0},
            ],
            'totalMinor': 5200000,
            'taxMinor': 355800,
            'currency': 'NGN',
            'deliveryLegs': 2,
            'tax': {'name': 'VAT', 'countryCode': 'NG', 'rateBps': 750},
            'delivery': {
              'method': 'Delivery',
              'express': false,
              'totalMinor': 350000,
              'extrasBufferMinor': 100000,
              'extrasPolicy':
                  'Held as a refundable deposit and returned if unused.',
              'trips': [
                {
                  'kind': 'MaterialPickup',
                  'distanceMeters': 4200,
                  'durationSeconds': 900,
                  'baseMinor': 0,
                  'distanceFeeMinor': 0,
                  'handlingMinor': 0,
                  'expressMinor': 0,
                  'longDistanceMinor': 0,
                  'totalMinor': 0,
                  'freeTrip': 'Monthly',
                },
                {
                  'kind': 'Delivery',
                  'distanceMeters': 6500,
                  'durationSeconds': 1200,
                  'baseMinor': 150000,
                  'distanceFeeMinor': 200000,
                  'handlingMinor': 0,
                  'expressMinor': 0,
                  'longDistanceMinor': 0,
                  'totalMinor': 350000,
                  'freeTrip': null,
                },
              ],
            },
          });
        }
        if (options.path == '/api/pricing/me/free-trips') {
          return _jsonResponse({
            'monthlyAllowance': 2,
            'monthlyUsed': 0,
            'monthlyLeft': 2,
            'grantedLeft': 1,
            'totalLeft': 3,
            'grants': [
              {'grantId': 'g-1', 'tripsLeft': 1},
            ],
          });
        }
        if (options.path == '/api/orders') {
          placeAttempt++;
          capturedPlaceBody = Map<String, dynamic>.from(options.data as Map);
          if (placeAttempt == 1) {
            return _jsonResponse(
              {
                'orderId': 'ord-99',
                'designId': 'des-1',
                'tailorId': 't-1',
                'title': 'Royal Agbada',
                'status': 'Placed',
                'group': 'InProgress',
                'priceMinor': 4500000,
                'currency': 'NGN',
                'requiresMaterialPickup': true,
                'deliveryMethod': 'Delivery',
                'placedAtUtc': '2026-12-12T10:00:00Z',
                'cancellationTermsAcceptedAtUtc': '2026-12-12T10:00:00Z',
                'nextActions': ['Cancelled'],
                'events': [],
              },
              statusCode: 201,
            );
          }
          if (placeAttempt == 2) {
            return _jsonResponse({'error': 'Too many'}, statusCode: 409);
          }
          return _jsonResponse({'error': 'Maps down'}, statusCode: 503);
        }
        return _jsonResponse({}, statusCode: 404);
      });

      final repo = CheckoutRepositoryImpl(CheckoutRemoteDatasource(dio));
      final req = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: 'des-1',
        measurementVersionId: 'ver-1',
        deliveryMethod: DeliveryMethod.delivery,
        deliveryAddress: _sampleAddress(),
        samePickupAsDelivery: true,
        express: false,
        acceptCancellationTerms: true,
      );

      final charges = await repo.quoteOrder(req);
      expect(charges.totalMinor, 5200000);
      expect(charges.taxMinor, 355800);
      expect(charges.delivery?.trips.first.freeTrip, FreeTripSource.monthly);
      expect(
        charges.delivery?.extrasPolicy,
        'Held as a refundable deposit and returned if unused.',
      );

      final freeTrips = await repo.getFreeTrips();
      expect(freeTrips.totalLeft, 3);
      expect(freeTrips.grants.single.grantId, 'g-1');

      final placed = await repo.placeOrder(req);
      expect(placed.orderId, 'ord-99');
      expect(placed.status, OrderStatus.placed);
      expect(capturedPlaceBody?['acceptCancellationTerms'], isTrue);

      await expectLater(
        () => repo.placeOrder(req),
        throwsA(
          isA<ConflictFailure>().having(
            (e) => e.message,
            'message',
            CheckoutRemoteDatasource.tooManyWaitingOrdersMessage,
          ),
        ),
      );
      await expectLater(
        () => repo.placeOrder(req),
        throwsA(
          isA<ServerFailure>().having((e) => e.statusCode, 'statusCode', 503),
        ),
      );
    });
  });

  group('CustomerOrdersRepositoryImpl & Paystack helpers', () {
    test('parses order detail, starts payment, polls payment, maps 502/503',
        () async {
      var startPaymentCall = 0;
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
      dio.httpClientAdapter = _StubAdapter((options) async {
        if (options.path == '/api/orders/ord-1/payments') {
          startPaymentCall++;
          if (startPaymentCall == 1) {
            return _jsonResponse(
              {
                'paymentId': 'pay-1',
                'reference': 'TF-REF-1',
                'provider': 'paystack',
                'authorizationUrl': 'https://checkout.paystack.com/abc',
                'amountMinor': 5200000,
                'currency': 'NGN',
                'taxMinor': 355800,
              },
              statusCode: 201,
            );
          }
          return _jsonResponse({'error': 'Gateway down'}, statusCode: 502);
        }
        if (options.path == '/api/payments/TF-REF-1') {
          return _jsonResponse({
            'paymentId': 'pay-1',
            'orderId': 'ord-1',
            'reference': 'TF-REF-1',
            'provider': 'paystack',
            'status': 'Succeeded',
            'amountMinor': 5200000,
            'currency': 'NGN',
            'taxMinor': 355800,
            'createdAtUtc': '2026-12-12T10:05:00Z',
            'paidAtUtc': '2026-12-12T10:06:00Z',
          });
        }
        return _jsonResponse({}, statusCode: 404);
      });

      final repo =
          CustomerOrdersRepositoryImpl(CustomerOrdersRemoteDatasource(dio));
      final checkout = await repo.startPayment('ord-1');
      expect(checkout.reference, 'TF-REF-1');
      expect(checkout.authorizationUrl, 'https://checkout.paystack.com/abc');

      final payment = await repo.getPayment('TF-REF-1');
      expect(payment.isSucceeded, isTrue);

      await expectLater(
        () => repo.startPayment('ord-1'),
        throwsA(
          isA<ServerFailure>().having(
            (e) => e.message,
            'message',
            CustomerOrdersRemoteDatasource.paymentsUnavailableMessage,
          ),
        ),
      );
    });

    test('shouldClosePaystackWebView detects callback and Paystack close URLs',
        () {
      expect(
        shouldClosePaystackWebView(
          url: 'https://tailorfit.ng/payments/callback?reference=TF-1',
          callbackUrl: 'https://tailorfit.ng/payments/callback',
        ),
        isTrue,
      );
      expect(
        shouldClosePaystackWebView(
          url: 'https://standard.paystack.co/close',
          callbackUrl: '',
        ),
        isTrue,
      );
      expect(
        shouldClosePaystackWebView(
          url: 'https://checkout.paystack.com/xyz123',
          callbackUrl: 'https://tailorfit.ng/payments/callback',
        ),
        isFalse,
      );
    });

    test(
        'NotificationRouteResolver customer order refresh titles are customer-only',
        () {
      for (final title in const [
        'Order accepted',
        'Payment received',
        'Order declined',
      ]) {
        expect(
          NotificationRouteResolver.isCustomerOrderRefreshTitle(
            title,
            UserRole.customer,
          ),
          isTrue,
        );
        expect(
          NotificationRouteResolver.isCustomerOrderRefreshTitle(
            title,
            UserRole.tailor,
          ),
          isFalse,
        );
        expect(
          NotificationRouteResolver.isCustomerOrderRefreshTitle(
            title,
            UserRole.rider,
          ),
          isFalse,
        );
      }
    });

    test('OrderChargeLineKind maps unknown values to neutral Additional charge',
        () {
      final unknown = OrderChargeLineKind.fromApi('InsuranceFee');
      expect(unknown, OrderChargeLineKind.other);
      expect(unknown.displayLabel, 'Additional charge');
    });

    test(
        'NotificationModels parses orderId and tripId and preserves on copyWith',
        () {
      final item = NotificationModels.fromJson({
        'id': 'n-1',
        'userId': 'u-1',
        'targetRole': 'Customer',
        'title': 'Order accepted',
        'body': 'Your tailor accepted the order.',
        'read': false,
        'createdAtUtc': '2026-12-12T10:00:00Z',
        'orderId': 'ord-42',
        'tripId': 'trip-7',
      });
      expect(item.orderId, 'ord-42');
      expect(item.tripId, 'trip-7');
      final readCopy = item.copyWith(read: true);
      expect(readCopy.orderId, 'ord-42');
      expect(readCopy.tripId, 'trip-7');
      expect(readCopy.read, isTrue);
    });

    test(
        'shouldRefreshCustomerOrderForNotification scopes by orderId with title fallback',
        () {
      // Exact orderId match reloads
      expect(
        shouldRefreshCustomerOrderForNotification(
          currentOrderId: 'ord-1',
          role: UserRole.customer,
          title: 'Anything',
          notificationOrderId: 'ord-1',
        ),
        isTrue,
      );
      // Different orderId does NOT reload even if title matches
      expect(
        shouldRefreshCustomerOrderForNotification(
          currentOrderId: 'ord-1',
          role: UserRole.customer,
          title: 'Order accepted',
          notificationOrderId: 'ord-2',
        ),
        isFalse,
      );
      // Null orderId falls back to title matching
      expect(
        shouldRefreshCustomerOrderForNotification(
          currentOrderId: 'ord-1',
          role: UserRole.customer,
          title: 'Order accepted',
          notificationOrderId: null,
        ),
        isTrue,
      );
      // Non-customer never refreshes customer detail
      expect(
        shouldRefreshCustomerOrderForNotification(
          currentOrderId: 'ord-1',
          role: UserRole.tailor,
          title: 'Order accepted',
          notificationOrderId: 'ord-1',
        ),
        isFalse,
      );
    });

    test('MethodChannelMapsPlatformBridge verifies native iOS key before ready',
        () async {
      TestWidgetsFlutterBinding.ensureInitialized();
      debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
      const channel = MethodChannel('tailorfit/maps');
      final calls = <MethodCall>[];
      var nativeReturn = false;

      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(channel, (call) async {
        calls.add(call);
        return nativeReturn;
      });
      addTearDown(() {
        debugDefaultTargetPlatformOverride = null;
        TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
            .setMockMethodCallHandler(channel, null);
      });

      final bridge = MethodChannelMapsPlatformBridge();
      const configWithKey = AppConfig(
        apiBaseUrl: 'https://api.example',
        googleMapsApiKey: 'test-ios-key',
      );

      // Native returns false -> not ready (safe fallback, no crash)
      expect(await bridge.ensureReady(configWithKey), isFalse);
      expect(calls.last.method, 'configureApiKey');
      expect(calls.last.arguments, 'test-ios-key');

      // Native confirms key configured -> ready
      nativeReturn = true;
      expect(await bridge.ensureReady(configWithKey), isTrue);
    });
  });
}
