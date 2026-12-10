import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/earnings/data/datasources/earnings_remote_datasource.dart';
import 'package:tailorfit_mobile/features/earnings/data/repositories/earnings_repository_impl.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/datasources/tailor_orders_remote_datasource.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/repositories/tailor_orders_repository_impl.dart';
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

void main() {
  test('OrderStatus plainLabel maps all 16 contract statuses to plain words',
      () {
    expect(OrderStatus.placed.plainLabel, 'New, waiting for you');
    expect(OrderStatus.accepted.plainLabel, 'Waiting for payment');
    expect(OrderStatus.paid.plainLabel, 'Paid');
    expect(
        OrderStatus.materialPickup.plainLabel, 'Rider collecting the fabric');
    expect(OrderStatus.materialReceived.plainLabel, 'Fabric with you');
    expect(OrderStatus.timelineIssued.plainLabel, 'Date set');
    expect(OrderStatus.cutting.plainLabel, 'Cutting');
    expect(OrderStatus.sewing.plainLabel, 'Sewing');
    expect(OrderStatus.fittingQc.plainLabel, 'Fitting and QC');
    expect(OrderStatus.readyForPickup.plainLabel, 'Ready');
    expect(OrderStatus.outForDelivery.plainLabel, 'With the rider');
    expect(OrderStatus.delivered.plainLabel, 'Delivered');
    expect(OrderStatus.completed.plainLabel, 'Completed');
    expect(OrderStatus.cancelled.plainLabel, 'Cancelled');
    expect(OrderStatus.disputed.plainLabel, 'On hold');
    expect(OrderStatus.rework.plainLabel, 'Changes requested');
  });

  test('NotificationRouteResolver routes tailor order titles to right segments',
      () {
    expect(
      NotificationRouteResolver.routeForTitle('New order'),
      NotificationRouteResolver.tailorOrdersNewRoute,
    );
    for (final title in const [
      'Payment received',
      'Material received',
      'Fabric on its way',
      'Rider on the way',
      'New handover code',
      'Changes requested',
      'Order disputed',
      'Order cancelled',
    ]) {
      expect(
        NotificationRouteResolver.routeForTitle(title),
        NotificationRouteResolver.tailorOrdersInProgressRoute,
        reason: 'Title "$title" should route to Orders In progress',
      );
    }
  });

  test(
      'TailorOrdersRepository parses list, detail, timeline, transition & tracking',
      () async {
    Map<String, dynamic>? capturedTransitionBody;
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      if (options.path == '/api/orders/me') {
        return _jsonResponse({
          'items': [
            {
              'orderId': 'ord-1',
              'title': 'Royal Agbada',
              'status': 'Placed',
              'group': 'InProgress',
              'priceMinor': 12500000,
              'currency': 'NGN',
              'placedAtUtc': '2026-12-10T10:00:00Z',
              'updatedAtUtc': '2026-12-10T10:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 20,
          'total': 1,
        });
      }
      if (options.path == '/api/orders/ord-1') {
        return _jsonResponse({
          'orderId': 'ord-1',
          'tailorId': 't-1',
          'title': 'Royal Agbada',
          'status': 'MaterialReceived',
          'group': 'InProgress',
          'priceMinor': 12500000,
          'currency': 'NGN',
          'requiresMaterialPickup': true,
          'deliveryMethod': 'Delivery',
          'placedAtUtc': '2026-12-10T10:00:00Z',
          'notes': 'Keep sleeves slightly tapered',
          'measurements': {
            'versionId': 'v-3',
            'setId': 'set-1',
            'number': 3,
            'isEstimate': true,
            'values': {'chestCm': 102.0, 'waistCm': 84.5},
            'notes': 'Prefers relaxed shoulder',
          },
          'nextActions': ['TimelineIssued', 'Disputed'],
          'events': [
            {
              'sequence': 1,
              'toStatus': 'Placed',
              'actor': 'Customer',
              'occurredAtUtc': '2026-12-10T10:00:00Z',
            },
          ],
        });
      }
      if (options.path == '/api/orders/ord-1/transitions') {
        capturedTransitionBody = Map<String, dynamic>.from(options.data as Map);
        return _jsonResponse({
          'orderId': 'ord-1',
          'title': 'Royal Agbada',
          'status': 'TimelineIssued',
          'priceMinor': 12500000,
          'currency': 'NGN',
          'requiresMaterialPickup': true,
          'completionDate': '2026-12-20',
          'nextActions': ['Cutting', 'Disputed'],
          'events': [
            {
              'sequence': 1,
              'toStatus': 'Placed',
              'actor': 'Customer',
              'occurredAtUtc': '2026-12-10T10:00:00Z',
            },
            {
              'sequence': 2,
              'fromStatus': 'MaterialReceived',
              'toStatus': 'TimelineIssued',
              'actor': 'Tailor',
              'occurredAtUtc': '2026-12-10T11:00:00Z',
            },
          ],
        });
      }
      if (options.path == '/api/orders/ord-1/tracking') {
        return _jsonResponse({
          'orderId': 'ord-1',
          'orderStatus': 'MaterialPickup',
          'trips': [
            {
              'tripId': 'trip-1',
              'kind': 'MaterialPickup',
              'status': 'Assigned',
              'stage': 'HeadingToDropoff',
              'handoverCode': '4821',
              'eta': {
                'toward': 'Dropoff',
                'distanceMeters': 2400,
                'durationSeconds': 360,
                'arrivesAtUtc': '2026-12-10T12:06:00Z',
                'source': 'Route',
              },
              'handovers': [],
            },
          ],
        });
      }
      return _jsonResponse({}, statusCode: 404);
    });

    final repo = TailorOrdersRepositoryImpl(TailorOrdersRemoteDatasource(dio));

    final page = await repo.listMyOrders(group: OrderGroup.inProgress);
    expect(page.items, hasLength(1));
    expect(page.items.first.status, OrderStatus.placed);

    final detail = await repo.getOrderDetail('ord-1');
    expect(detail.measurements?.number, 3);
    expect(detail.measurements?.isEstimate, isTrue);
    expect(detail.measurements?.values.chestCm, 102.0);
    expect(detail.notes, 'Keep sleeves slightly tapered');

    final updated = await repo.transitionOrder(
      orderId: 'ord-1',
      request: OrderTransitionRequest(
        to: OrderStatus.timelineIssued,
        completionDate: DateTime(2026, 12, 20),
      ),
    );
    expect(capturedTransitionBody, {
      'to': 'TimelineIssued',
      'completionDate': '2026-12-20',
    });
    expect(updated.status, OrderStatus.timelineIssued);
    expect(updated.nextActions, [OrderStatus.cutting, OrderStatus.disputed]);

    final tracking = await repo.getOrderTracking('ord-1');
    expect(tracking.trips.first.handoverCode, '4821');
    expect(tracking.trips.first.shouldShowHandoverCode, isTrue);

    final liveEvent = TailorOrderModels.parseTripLocationEvent({
      'orderId': 'ord-1',
      'tripId': 'trip-1',
      'kind': 'MaterialPickup',
      'stage': 'HeadingToDropoff',
      'recordedAtUtc': '2026-12-10T12:02:00Z',
      'eta': {
        'toward': 'Dropoff',
        'distanceMeters': 900,
        'durationSeconds': 180,
        'arrivesAtUtc': '2026-12-10T12:05:00Z',
        'source': 'Route',
      },
    });
    expect(liveEvent, isNotNull);
    final patched = tracking.applyLocationEvent(liveEvent!);
    expect(patched.trips.first.eta?.durationSeconds, 180);
  });

  test(
      'EarningsRepository handles 404 account, passive location header, 403/503, payouts & invoices',
      () async {
    String? capturedLocationHeader;
    Map<String, dynamic>? capturedTicketBody;
    var putCall = 0;

    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      if (options.path == '/api/payouts/account' && options.method == 'GET') {
        return _jsonResponse({'error': 'None'}, statusCode: 404);
      }
      if (options.path == '/api/payouts/banks') {
        return _jsonResponse([
          {'code': '058', 'name': 'GTBank'},
        ]);
      }
      if (options.path == '/api/payouts/account' && options.method == 'PUT') {
        putCall++;
        capturedLocationHeader =
            options.headers['X-TailorFit-Location']?.toString();
        if (putCall == 1) {
          return _jsonResponse({
            'bankCode': '058',
            'bankName': 'GTBank',
            'accountNumberMasked': '******6789',
            'accountName': 'ADA OKEKE',
            'currency': 'NGN',
            'verifiedAtUtc': '2026-12-10T10:00:00Z',
            'payableFromUtc': '2026-12-11T10:00:00Z',
          });
        }
        if (putCall == 2) {
          return _jsonResponse(
            {'error': 'This account cannot be used.'},
            statusCode: 403,
          );
        }
        return _jsonResponse({'error': 'Unavailable'}, statusCode: 503);
      }
      if (options.path == '/api/payouts/me') {
        return _jsonResponse({
          'items': [
            {
              'payoutId': 'pay-1',
              'userId': 'u-1',
              'kind': 'Tailor',
              'purpose': 'TailorAdvance',
              'orderId': 'ord-1',
              'amountMinor': 6000000,
              'currency': 'NGN',
              'status': 'Paid',
              'attempts': 1,
              'createdAtUtc': '2026-12-10T10:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 20,
          'total': 1,
        });
      }
      if (options.path == '/api/payouts/fabric-invoices') {
        return _jsonResponse({
          'items': [
            {
              'invoiceId': 'FDI-1001',
              'orderId': 'ord-1',
              'userId': 'u-1',
              'liableParty': 'Tailor',
              'amountMinor': 1500000,
              'paidMinor': 0,
              'outstandingMinor': 1500000,
              'currency': 'NGN',
              'status': 'Unpaid',
              'reason': 'Fabric scorched during pressing',
              'agreementVersion': '2026-12-10',
              'agreementAcceptedAtUtc': '2026-12-01T08:00:00Z',
              'issuedAtUtc': '2026-12-10T09:00:00Z',
              'dueAtUtc': '2026-12-24T09:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 20,
          'total': 1,
        });
      }
      if (options.path == '/api/support/tickets') {
        capturedTicketBody = Map<String, dynamic>.from(options.data as Map);
        return _jsonResponse({'id': 'tkt-1'}, statusCode: 201);
      }
      return _jsonResponse({}, statusCode: 404);
    });

    final repo = EarningsRepositoryImpl(EarningsRemoteDatasource(dio));
    expect(await repo.getPayoutAccount(), isNull);

    final banks = await repo.listBanks();
    expect(banks.single.name, 'GTBank');

    final saved = await repo.savePayoutAccount(
      bankCode: '058',
      accountNumber: '0123456789',
      locationHeader: '9.05785,7.49508',
    );
    expect(capturedLocationHeader, '9.05785,7.49508');
    expect(saved.accountName, 'ADA OKEKE');

    await expectLater(
      () =>
          repo.savePayoutAccount(bankCode: '058', accountNumber: '0123456789'),
      throwsA(
        isA<ForbiddenFailure>().having(
          (e) => e.message,
          'message',
          'This account cannot be used.',
        ),
      ),
    );
    await expectLater(
      () =>
          repo.savePayoutAccount(bankCode: '058', accountNumber: '0123456789'),
      throwsA(
        isA<ServerFailure>().having(
          (e) => e.message,
          'message',
          EarningsRemoteDatasource.bankCheckUnavailableMessage,
        ),
      ),
    );

    final payouts = await repo.listMyPayouts();
    expect(
      payouts.items.single.purpose.plainLabel,
      'Advance when the fabric arrived',
    );

    final invoices = await repo.listFabricInvoices();
    expect(invoices.items.single.invoiceId, 'FDI-1001');

    await repo.createSupportTicket(
      orderId: 'ord-1',
      subject: 'Fabric damage invoice FDI-1001',
      description: 'Please review',
    );
    expect(capturedTicketBody?['orderId'], 'ord-1');
  });
}
