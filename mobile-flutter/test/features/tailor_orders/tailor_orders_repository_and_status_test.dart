import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/earnings/data/datasources/earnings_remote_datasource.dart';
import 'package:tailorfit_mobile/features/earnings/data/repositories/earnings_repository_impl.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/datasources/tailor_orders_remote_datasource.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/repositories/tailor_orders_repository_impl.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/repositories/tailor_orders_repository.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/state/tailor_orders_providers.dart';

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

  test('NotificationRouteResolver routes tailor order titles only for tailor',
      () {
    expect(
      NotificationRouteResolver.routeForTitle('New order', UserRole.tailor),
      NotificationRouteResolver.tailorOrdersNewRoute,
    );
    expect(
      NotificationRouteResolver.routeForTitle(
        'Payment received',
        UserRole.customer,
      ),
      NotificationRouteResolver.customerOrdersRoute,
    );
    expect(
      NotificationRouteResolver.routeForTitle(
        'Rider on the way',
        UserRole.rider,
      ),
      isNull,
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
        NotificationRouteResolver.routeForTitle(title, UserRole.tailor),
        NotificationRouteResolver.tailorOrdersInProgressRoute,
        reason: 'Title "$title" should route tailor to Orders In progress',
      );
      final customerRoute =
          NotificationRouteResolver.routeForTitle(title, UserRole.customer);
      expect(
        customerRoute,
        isNot(startsWith('/tailor')),
        reason: 'Customer must not be routed to tailor shell for "$title"',
      );
      expect(
        NotificationRouteResolver.routeForTitle(title, UserRole.rider),
        isNull,
        reason: 'Rider must not be routed to tailor shell for "$title"',
      );
      expect(
        NotificationRouteResolver.isTailorOrderNotificationTitle(
          title,
          UserRole.tailor,
        ),
        isTrue,
      );
      expect(
        NotificationRouteResolver.isTailorOrderNotificationTitle(
          title,
          UserRole.customer,
        ),
        isFalse,
      );
      expect(
        NotificationRouteResolver.isTailorOrderNotificationTitle(
          title,
          UserRole.rider,
        ),
        isFalse,
      );
    }

    expect(
      NotificationRouteResolver.isTrackingRefreshTitle(
        'Rider on the way',
        UserRole.tailor,
      ),
      isTrue,
    );
    expect(
      NotificationRouteResolver.isTrackingRefreshTitle(
        'Rider on the way',
        UserRole.customer,
      ),
      isFalse,
    );
    expect(
      NotificationRouteResolver.isTrackingRefreshTitle(
        'New handover code',
        UserRole.rider,
      ),
      isFalse,
    );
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
            'gender': 'Male',
            'number': 3,
            'isEstimate': true,
            'values': {'chestCm': 102.0, 'waistCm': 84.5},
            'notes': 'Prefers relaxed shoulder',
          },
          'designPhotoUrls': ['https://photos.test/cover.jpg'],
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
    expect(detail.measurements?.gender, Gender.male);
    expect(detail.designPhotoUrls, ['https://photos.test/cover.jpg']);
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

  group('TailorOrdersQueueController pagination', () {
    OrderSummary summary(String id, OrderStatus status) => OrderSummary(
          orderId: id,
          title: 'Order $id',
          status: status,
          group: OrderGroup.inProgress,
          priceMinor: 5000000,
          currency: 'NGN',
          placedAtUtc: DateTime.utc(2026, 12, 10),
          updatedAtUtc: DateTime.utc(2026, 12, 10),
        );

    test(
        'New segment and badge load Placed orders across pages with pageSize 50 while In progress pages normally',
        () async {
      final calls = <(int page, int pageSize)>[];
      final repo = _PagedOrdersRepo((group, page, pageSize) async {
        calls.add((page, pageSize));
        if (pageSize == 50) {
          if (page == 1) {
            return OrderPage(
              items: [
                for (var i = 0; i < 50; i++)
                  summary('active-$i', OrderStatus.sewing),
              ],
              page: 1,
              pageSize: 50,
              total: 52,
            );
          }
          return OrderPage(
            items: [
              summary('active-50', OrderStatus.cutting),
              summary('placed-page-2', OrderStatus.placed),
            ],
            page: 2,
            pageSize: 50,
            total: 52,
          );
        }
        // Normal paging for In progress (pageSize 20)
        if (page == 1) {
          return OrderPage(
            items: [
              for (var i = 0; i < 20; i++) summary('ip-$i', OrderStatus.sewing),
            ],
            page: 1,
            pageSize: 20,
            total: 25,
          );
        }
        return OrderPage(
          items: [
            for (var i = 20; i < 25; i++) summary('ip-$i', OrderStatus.cutting),
          ],
          page: 2,
          pageSize: 20,
          total: 25,
        );
      });

      final controller = TailorOrdersQueueController(repo);
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      expect(calls, [(1, 50), (2, 50)]);
      expect(controller.state.newCount, 1);
      expect(
        controller.state.visibleItems.map((o) => o.orderId),
        ['placed-page-2'],
      );
      expect(controller.state.hasMore, isFalse);

      // In progress still pages normally with pageSize 20
      await controller.selectSegment(TailorOrderSegment.inProgress);
      expect(controller.state.visibleItems, hasLength(20));
      expect(controller.state.hasMore, isTrue);

      await controller.loadMore();
      expect(controller.state.visibleItems, hasLength(25));
      expect(controller.state.hasMore, isFalse);
      expect(calls.sublist(2), [(1, 20), (2, 20)]);

      controller.dispose();
    });

    test('loadMore on New keeps advancing when a page has no Placed items',
        () async {
      var failPage2Once = true;
      final fetchedPages = <int>[];
      final repo = _PagedOrdersRepo((group, page, pageSize) async {
        fetchedPages.add(page);
        if (page == 1) {
          return OrderPage(
            items: [summary('placed-1', OrderStatus.placed)],
            page: 1,
            pageSize: 50,
            total: 3,
          );
        }
        if (page == 2) {
          if (failPage2Once) {
            failPage2Once = false;
            throw const NetworkFailure();
          }
          // Page 2 has no Placed items
          return OrderPage(
            items: [summary('sewing-2', OrderStatus.sewing)],
            page: 2,
            pageSize: 50,
            total: 3,
          );
        }
        return OrderPage(
          items: [summary('placed-3', OrderStatus.placed)],
          page: 3,
          pageSize: 50,
          total: 3,
        );
      });

      final controller = TailorOrdersQueueController(repo);
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      // Initial load stopped after page 2 failed, preserving page 1 with hasMore=true
      expect(controller.state.newCount, 1);
      expect(controller.state.hasMore, isTrue);

      // Calling loadMore on New fetches page 2 (no Placed) and keeps going to page 3
      await controller.loadMore();
      expect(fetchedPages, [1, 2, 2, 3]);
      expect(controller.state.newCount, 2);
      expect(
        controller.state.visibleItems.map((o) => o.orderId),
        ['placed-1', 'placed-3'],
      );
      expect(controller.state.hasMore, isFalse);

      controller.dispose();
    });

    test('loadNewOrders ignores concurrent calls while a drain is in flight',
        () async {
      final firstPageGate = Completer<OrderPage>();
      var requestCount = 0;
      final repo = _PagedOrdersRepo((group, page, pageSize) {
        requestCount++;
        if (requestCount == 1) return firstPageGate.future;
        return Future.value(
          OrderPage(
            items: [summary('placed-1', OrderStatus.placed)],
            page: 1,
            pageSize: 50,
            total: 1,
          ),
        );
      });

      final controller = TailorOrdersQueueController(repo);
      // Constructor starts initial loadNewOrders(); trigger overlapping silent refresh
      final overlapping = controller.loadNewOrders(silent: true);
      await overlapping;
      expect(requestCount, 1);

      firstPageGate.complete(
        OrderPage(
          items: [summary('placed-1', OrderStatus.placed)],
          page: 1,
          pageSize: 50,
          total: 1,
        ),
      );
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      // Once initial drain finishes, a subsequent refresh runs normally
      await controller.loadNewOrders(silent: true);
      expect(requestCount, 2);

      controller.dispose();
    });
  });

  group('OrderTracking & TailorOrderDetailController live tracking fixes', () {
    OrderDetail detailFor(OrderStatus status) => OrderDetail(
          orderId: 'ord-1',
          tailorId: 't-1',
          title: 'Royal Agbada',
          status: status,
          group: status == OrderStatus.completed
              ? OrderGroup.completed
              : status == OrderStatus.cancelled
                  ? OrderGroup.cancelled
                  : OrderGroup.inProgress,
          priceMinor: 12500000,
          currency: 'NGN',
          requiresMaterialPickup: true,
          deliveryMethod: DeliveryMethod.delivery,
          placedAtUtc: DateTime.utc(2026, 12, 10),
          nextActions: const [],
          events: const [],
        );

    OrderTimeline timelineFor(OrderStatus status) => OrderTimeline(
          orderId: 'ord-1',
          title: 'Royal Agbada',
          status: status,
          priceMinor: 12500000,
          currency: 'NGN',
          requiresMaterialPickup: true,
          nextActions: const [],
          events: const [],
        );

    test('applyLocationEvent clears stale ETA when event.eta is null', () {
      final tracking = OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'OutForDelivery',
        trips: [
          TripTracking(
            tripId: 'trip-1',
            kind: TripKind.delivery,
            status: 'Assigned',
            stage: TripStage.headingToPickup,
            handoverCode: '4821',
            eta: TripEta(
              toward: 'Pickup',
              distanceMeters: 1500,
              durationSeconds: 300,
              arrivesAtUtc: DateTime.utc(2026, 12, 10, 12, 5),
              source: 'Route',
            ),
            handovers: const [],
          ),
        ],
      );

      final updated = tracking.applyLocationEvent(
        TripLocationEvent(
          orderId: 'ord-1',
          tripId: 'trip-1',
          kind: TripKind.delivery,
          stage: 'HeadingToDropoff',
          recordedAtUtc: DateTime.utc(2026, 12, 10, 12, 6),
          eta: null,
        ),
      );

      expect(updated.trips.single.stage, TripStage.headingToDropoff);
      expect(updated.trips.single.eta, isNull);
    });

    test(
        'Delivery handover code hides after pickup and stage change re-fetches tracking',
        () async {
      const deliveryBeforePickup = TripTracking(
        tripId: 'trip-del',
        kind: TripKind.delivery,
        status: 'Assigned',
        stage: TripStage.headingToPickup,
        handoverCode: '9921',
        handovers: [],
      );
      expect(deliveryBeforePickup.shouldShowHandoverCode, isTrue);

      final deliveryWithPickedUpAt = TripTracking(
        tripId: 'trip-del',
        kind: TripKind.delivery,
        status: 'PickedUp',
        stage: TripStage.headingToPickup,
        handoverCode: '9921',
        pickedUpAtUtc: DateTime.utc(2026, 12, 10, 12, 10),
        handovers: const [],
      );
      expect(deliveryWithPickedUpAt.shouldShowHandoverCode, isFalse);

      var trackingCalls = 0;
      var currentTracking = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'OutForDelivery',
        trips: [deliveryBeforePickup],
      );
      final repo = _TrackingTestRepo(
        detail: detailFor(OrderStatus.outForDelivery),
        timeline: timelineFor(OrderStatus.outForDelivery),
        onGetTracking: () async {
          trackingCalls++;
          return currentTracking;
        },
      );
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);

      final controller = TailorOrderDetailController(
        orderId: 'ord-1',
        repository: repo,
        realtime: realtime,
        pollInterval: const Duration(hours: 1),
      );
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      expect(trackingCalls, 1);
      expect(
        controller.state.tracking!.trips.single.shouldShowHandoverCode,
        isTrue,
      );

      // Server clears code on pickup; live event arrives first with stage HeadingToDropoff
      currentTracking = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'OutForDelivery',
        trips: [
          TripTracking(
            tripId: 'trip-del',
            kind: TripKind.delivery,
            status: 'PickedUp',
            stage: TripStage.headingToDropoff,
            handoverCode: null,
            handovers: [],
          ),
        ],
      );
      realtime.emitTestEvent('TripLocation', {
        'orderId': 'ord-1',
        'tripId': 'trip-del',
        'kind': 'Delivery',
        'stage': 'HeadingToDropoff',
        'recordedAtUtc': '2026-12-10T12:10:00Z',
      });
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      expect(
        controller.state.tracking!.trips.single.shouldShowHandoverCode,
        isFalse,
      );
      expect(trackingCalls, 2);

      controller.dispose();
    });

    test(
        '30-second tracking poll does not run on Completed/Cancelled orders and stops when trips finish',
        () async {
      // 1. Completed and Cancelled orders never poll
      for (final terminalStatus in [
        OrderStatus.completed,
        OrderStatus.cancelled,
      ]) {
        var terminalTrackingCalls = 0;
        final terminalRepo = _TrackingTestRepo(
          detail: detailFor(terminalStatus),
          timeline: timelineFor(terminalStatus),
          onGetTracking: () async {
            terminalTrackingCalls++;
            return OrderTracking(
              orderId: 'ord-1',
              orderStatus: terminalStatus.apiValue,
              trips: const [],
            );
          },
        );
        final realtime = RealtimeNotificationService();
        addTearDown(realtime.dispose);
        final terminalController = TailorOrderDetailController(
          orderId: 'ord-1',
          repository: terminalRepo,
          realtime: realtime,
          pollInterval: const Duration(milliseconds: 20),
        );
        await Future<void>.delayed(const Duration(milliseconds: 80));
        expect(
          terminalTrackingCalls,
          0,
          reason: '${terminalStatus.apiValue} order should not poll tracking',
        );
        terminalController.dispose();
      }

      // 2. Active trip polls, then stops once trip transitions to Completed
      var activeTrackingCalls = 0;
      var trackingResponse = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'OutForDelivery',
        trips: [
          TripTracking(
            tripId: 'trip-1',
            kind: TripKind.delivery,
            status: 'Assigned',
            stage: TripStage.headingToPickup,
            handovers: [],
          ),
        ],
      );
      final activeRepo = _TrackingTestRepo(
        detail: detailFor(OrderStatus.outForDelivery),
        timeline: timelineFor(OrderStatus.outForDelivery),
        onGetTracking: () async {
          activeTrackingCalls++;
          return trackingResponse;
        },
      );
      final realtime2 = RealtimeNotificationService();
      addTearDown(realtime2.dispose);
      final activeController = TailorOrderDetailController(
        orderId: 'ord-1',
        repository: activeRepo,
        realtime: realtime2,
        pollInterval: const Duration(milliseconds: 25),
      );
      await Future<void>.delayed(const Duration(milliseconds: 90));
      expect(activeTrackingCalls, greaterThan(1));

      // Trip finishes -> poll stops
      trackingResponse = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'Delivered',
        trips: [
          TripTracking(
            tripId: 'trip-1',
            kind: TripKind.delivery,
            status: 'Completed',
            stage: TripStage.completed,
            handovers: [],
          ),
        ],
      );
      await activeController.refreshTracking();
      final callsAfterFinish = activeTrackingCalls;
      await Future<void>.delayed(const Duration(milliseconds: 90));
      expect(activeTrackingCalls, callsAfterFinish);

      activeController.dispose();
    });

    test('re-fetches tracking when TripLocation arrives for an unknown tripId',
        () async {
      var trackingCalls = 0;
      var currentTracking = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'ReadyForPickup',
        trips: [
          TripTracking(
            tripId: 'trip-fab',
            kind: TripKind.materialPickup,
            status: 'Completed',
            stage: TripStage.completed,
            handovers: [],
          ),
        ],
      );
      final repo = _TrackingTestRepo(
        detail: detailFor(OrderStatus.readyForPickup),
        timeline: timelineFor(OrderStatus.readyForPickup),
        onGetTracking: () async {
          trackingCalls++;
          return currentTracking;
        },
      );
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);

      final controller = TailorOrderDetailController(
        orderId: 'ord-1',
        repository: repo,
        realtime: realtime,
        pollInterval: const Duration(hours: 1),
      );
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);
      expect(trackingCalls, 1);

      currentTracking = const OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'OutForDelivery',
        trips: [
          TripTracking(
            tripId: 'trip-fab',
            kind: TripKind.materialPickup,
            status: 'Completed',
            stage: TripStage.completed,
            handovers: [],
          ),
          TripTracking(
            tripId: 'trip-del',
            kind: TripKind.delivery,
            status: 'Assigned',
            stage: TripStage.headingToPickup,
            handoverCode: '7741',
            handovers: [],
          ),
        ],
      );
      realtime.emitTestEvent('TripLocation', {
        'orderId': 'ord-1',
        'tripId': 'trip-del',
        'kind': 'Delivery',
        'stage': 'HeadingToPickup',
        'recordedAtUtc': '2026-12-12T12:00:00Z',
      });
      await Future<void>.delayed(Duration.zero);
      await Future<void>.delayed(Duration.zero);

      expect(trackingCalls, 2);
      expect(
        controller.state.tracking?.trips.any((t) => t.tripId == 'trip-del'),
        isTrue,
      );

      controller.dispose();
    });
  });
}

class _PagedOrdersRepo implements TailorOrdersRepository {
  final Future<OrderPage> Function(OrderGroup? group, int page, int pageSize)
      _onList;

  _PagedOrdersRepo(this._onList);

  @override
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) =>
      _onList(group, page, pageSize);

  @override
  Future<OrderDetail> getOrderDetail(String orderId) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) =>
      throw UnimplementedError();

  @override
  Future<OrderTracking> getOrderTracking(String orderId) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}

class _TrackingTestRepo implements TailorOrdersRepository {
  final OrderDetail detail;
  final OrderTimeline timeline;
  final Future<OrderTracking> Function() onGetTracking;

  _TrackingTestRepo({
    required this.detail,
    required this.timeline,
    required this.onGetTracking,
  });

  @override
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderDetail> getOrderDetail(String orderId) async => detail;

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) => onGetTracking();

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}
