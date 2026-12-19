import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/data/datasources/customer_orders_remote_datasource.dart';
import 'package:tailorfit_mobile/features/customer_orders/data/repositories/customer_orders_repository_impl.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/handover_pin_setting.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/payment_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/services/customer_order_stepper.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/widgets/live_tracking_section.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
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

CustomerOrderDetail _detailFor({
  required OrderStatus status,
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
  bool requiresMaterialPickup = true,
  DateTime? completionDate,
  List<OrderEvent> events = const [],
}) {
  return CustomerOrderDetail(
    orderId: 'ord-1',
    designId: 'des-1',
    tailorId: 't-1',
    title: 'Royal Agbada',
    status: status,
    group: status == OrderStatus.completed
        ? OrderGroup.completed
        : status == OrderStatus.cancelled
            ? OrderGroup.cancelled
            : OrderGroup.inProgress,
    priceMinor: 4500000,
    currency: 'NGN',
    requiresMaterialPickup: requiresMaterialPickup,
    deliveryMethod: deliveryMethod,
    completionDate: completionDate,
    placedAtUtc: DateTime.utc(2026, 12, 10),
    nextActions: const [],
    events: events,
  );
}

void main() {
  group('buildCustomerOrderSteps', () {
    test('delivery order includes fabric pickup and on the way steps', () {
      final detail = _detailFor(
        status: OrderStatus.sewing,
        deliveryMethod: DeliveryMethod.delivery,
        requiresMaterialPickup: true,
        completionDate: DateTime.utc(2026, 12, 22),
      );

      final model = buildCustomerOrderSteps(detail);
      expect(model.banner, isNull);
      expect(
        model.steps.map((s) => s.label).toList(),
        [
          'Order placed',
          'Accepted by tailor',
          'Paid',
          'Fabric collected',
          'Fabric with tailor',
          'Date set',
          'Being made',
          'Ready',
          'On the way',
          'Delivered',
          'Completed',
        ],
      );

      final dateSetStep = model.steps
          .firstWhere((s) => s.id == CustomerOrderStepId.timelineIssued);
      expect(dateSetStep.detail, '22 Dec 2026');
      expect(dateSetStep.state, CustomerStepState.completed);

      final beingMadeStep =
          model.steps.firstWhere((s) => s.id == CustomerOrderStepId.beingMade);
      expect(beingMadeStep.detail, 'Sewing');
      expect(beingMadeStep.state, CustomerStepState.current);
    });

    test('self-pickup order omits fabric steps and On the way, uses Collected',
        () {
      final detail = _detailFor(
        status: OrderStatus.delivered,
        deliveryMethod: DeliveryMethod.selfPickup,
        requiresMaterialPickup: true,
      );

      final model = buildCustomerOrderSteps(detail);
      expect(
        model.steps.map((s) => s.label).toList(),
        [
          'Order placed',
          'Accepted by tailor',
          'Paid',
          'Date set',
          'Being made',
          'Ready',
          'Collected',
          'Completed',
        ],
      );
      expect(
        customerOrderStatusLabel(
          OrderStatus.delivered,
          deliveryMethod: DeliveryMethod.selfPickup,
        ),
        'Collected',
      );
    });

    test('delivery order with requiresMaterialPickup false omits fabric steps',
        () {
      final detail = _detailFor(
        status: OrderStatus.cutting,
        deliveryMethod: DeliveryMethod.delivery,
        requiresMaterialPickup: false,
      );

      final model = buildCustomerOrderSteps(detail);
      expect(model.steps.any((s) => s.label == 'Fabric collected'), isFalse);
      expect(model.steps.any((s) => s.label == 'Fabric with tailor'), isFalse);
      expect(model.steps.any((s) => s.label == 'On the way'), isTrue);
      final beingMade =
          model.steps.firstWhere((s) => s.id == CustomerOrderStepId.beingMade);
      expect(beingMade.detail, 'Cutting');
    });

    test('Cancelled, Disputed and Rework show exception banners with reason',
        () {
      final disputed = buildCustomerOrderSteps(
        _detailFor(
          status: OrderStatus.disputed,
          events: [
            OrderEvent(
              sequence: 1,
              toStatus: OrderStatus.paid,
              actor: OrderActor.customer,
              occurredAtUtc: DateTime.utc(2026, 12, 10),
            ),
            OrderEvent(
              sequence: 2,
              fromStatus: OrderStatus.paid,
              toStatus: OrderStatus.disputed,
              actor: OrderActor.customer,
              reason: 'Wrong fabric shade delivered',
              occurredAtUtc: DateTime.utc(2026, 12, 11),
            ),
          ],
        ),
      );
      expect(disputed.banner?.kind, CustomerOrderBannerKind.disputed);
      expect(
        disputed.banner?.title,
        'On hold, our team is looking into it',
      );
      expect(disputed.banner?.reason, 'Wrong fabric shade delivered');

      final rework = buildCustomerOrderSteps(
        _detailFor(
          status: OrderStatus.rework,
          events: [
            OrderEvent(
              sequence: 1,
              toStatus: OrderStatus.delivered,
              actor: OrderActor.rider,
              occurredAtUtc: DateTime.utc(2026, 12, 11),
            ),
            OrderEvent(
              sequence: 2,
              fromStatus: OrderStatus.delivered,
              toStatus: OrderStatus.rework,
              actor: OrderActor.customer,
              reason: 'Sleeves need 2cm let out',
              occurredAtUtc: DateTime.utc(2026, 12, 12),
            ),
          ],
        ),
      );
      expect(rework.banner?.kind, CustomerOrderBannerKind.rework);
      expect(rework.banner?.title, 'Back with the tailor for changes');
      expect(rework.banner?.reason, 'Sleeves need 2cm let out');
    });
  });

  group('OrderTracking & RiderLocation parsing and live updates', () {
    test(
        'parses riderLocation, updates on TripLocation, and handles null coords',
        () {
      final tracking = TailorOrderModels.parseOrderTracking({
        'orderId': 'ord-1',
        'orderStatus': 'OutForDelivery',
        'customerPinRequired': true,
        'trips': [
          {
            'tripId': 'trip-1',
            'kind': 'Delivery',
            'status': 'PickedUp',
            'stage': 'HeadingToDropoff',
            'riderVehicleType': 'Bike',
            'handoverCode': '4821',
            'riderLocation': {
              'latitude': 6.45,
              'longitude': 3.39,
              'recordedAtUtc': '2026-12-12T10:00:00Z',
              'ageSeconds': 45,
              'isStale': true,
            },
            'eta': {
              'toward': 'Dropoff',
              'distanceMeters': 2400,
              'durationSeconds': 480,
              'arrivesAtUtc': '2026-12-12T10:08:00Z',
              'source': 'Estimate',
            },
            'handovers': [],
          },
        ],
      });

      expect(tracking.trips.single.riderLocation?.isStale, isTrue);
      expect(tracking.trips.single.riderLocation?.ageSeconds, 45);
      expect(tracking.trips.single.shouldShowCustomerHandoverCode, isTrue);
      expect(
        LiveTrackingSection.formatEta(
          tracking.trips.single.eta!,
          nowUtc: DateTime.utc(2026, 12, 12, 10, 0),
        ),
        'Arrives in about 8 min (2.4 km), estimated',
      );

      // Event with coordinates clears staleness and moves marker
      final withCoords = TailorOrderModels.parseTripLocationEvent({
        'orderId': 'ord-1',
        'tripId': 'trip-1',
        'kind': 'Delivery',
        'stage': 'HeadingToDropoff',
        'latitude': 6.46,
        'longitude': 3.40,
        'recordedAtUtc': '2026-12-12T10:02:00Z',
        'eta': {
          'toward': 'Dropoff',
          'distanceMeters': 1200,
          'durationSeconds': 240,
          'arrivesAtUtc': '2026-12-12T10:06:00Z',
          'source': 'Route',
        },
      });
      final afterCoords = tracking.applyLocationEvent(withCoords!);
      expect(afterCoords.trips.single.riderLocation?.latitude, 6.46);
      expect(afterCoords.trips.single.riderLocation?.isStale, isFalse);
      expect(afterCoords.trips.single.eta?.distanceMeters, 1200);

      // Event with null coordinates updates ETA only and preserves last location
      final withoutCoords = TailorOrderModels.parseTripLocationEvent({
        'orderId': 'ord-1',
        'tripId': 'trip-1',
        'kind': 'Delivery',
        'stage': 'HeadingToDropoff',
        'latitude': null,
        'longitude': null,
        'recordedAtUtc': '2026-12-12T10:03:00Z',
        'eta': {
          'toward': 'Dropoff',
          'distanceMeters': 600,
          'durationSeconds': 120,
          'arrivesAtUtc': '2026-12-12T10:05:00Z',
          'source': 'Route',
        },
      });
      final afterNullCoords = afterCoords.applyLocationEvent(withoutCoords!);
      expect(afterNullCoords.trips.single.riderLocation?.latitude, 6.46);
      expect(afterNullCoords.trips.single.eta?.distanceMeters, 600);
    });

    test('shouldShowCustomerHandoverCode hides once customer handover finishes',
        () {
      const fabricBeforePickup = TripTracking(
        tripId: 't-fab',
        kind: TripKind.materialPickup,
        status: 'Assigned',
        stage: TripStage.headingToPickup,
        handoverCode: '1234',
        handovers: [],
      );
      expect(fabricBeforePickup.shouldShowCustomerHandoverCode, isTrue);

      final fabricAfterPickup = TripTracking(
        tripId: 't-fab',
        kind: TripKind.materialPickup,
        status: 'PickedUp',
        stage: TripStage.headingToDropoff,
        handoverCode: '1234',
        pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        handovers: const [],
      );
      expect(fabricAfterPickup.shouldShowCustomerHandoverCode, isFalse);

      const deliveryCompleted = TripTracking(
        tripId: 't-del',
        kind: TripKind.delivery,
        status: 'Completed',
        stage: TripStage.completed,
        handoverCode: '4821',
        handovers: [],
      );
      expect(deliveryCompleted.shouldShowCustomerHandoverCode, isFalse);
    });
  });

  group('CustomerOrdersRepositoryImpl T23 endpoints', () {
    test(
        'lists orders, gets tracking, confirms receipt, creates ticket, manages PIN & handles 409',
        () async {
      var confirmCalls = 0;
      var pinPutCalls = 0;
      Map<String, dynamic>? ticketBody;
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
      dio.httpClientAdapter = _StubAdapter((options) async {
        if (options.path == '/api/orders/me') {
          return _jsonResponse({
            'items': [
              {
                'orderId': 'ord-1',
                'title': 'Royal Agbada',
                'status': 'Disputed',
                'group': 'InProgress',
                'priceMinor': 4500000,
                'currency': 'NGN',
                'placedAtUtc': '2026-12-10T10:00:00Z',
                'updatedAtUtc': '2026-12-11T10:00:00Z',
              },
            ],
            'page': 1,
            'pageSize': 20,
            'total': 1,
          });
        }
        if (options.path == '/api/orders/ord-1/tracking') {
          return _jsonResponse({
            'orderId': 'ord-1',
            'orderStatus': 'OutForDelivery',
            'customerPinRequired': false,
            'trips': [],
          });
        }
        if (options.path == '/api/orders/ord-1/confirm-receipt') {
          confirmCalls++;
          if (confirmCalls == 1) {
            return _jsonResponse({
              'orderId': 'ord-1',
              'title': 'Royal Agbada',
              'status': 'Completed',
              'priceMinor': 4500000,
              'currency': 'NGN',
              'requiresMaterialPickup': true,
              'nextActions': [],
              'events': [],
            });
          }
          return _jsonResponse(
            {'error': 'Order changed meanwhile.'},
            statusCode: 409,
          );
        }
        if (options.path == '/api/support/tickets') {
          ticketBody = Map<String, dynamic>.from(options.data as Map);
          return _jsonResponse({'ticketId': 'tkt-1'}, statusCode: 201);
        }
        if (options.path == '/api/customers/me/handover-pin' &&
            options.method == 'GET') {
          return _jsonResponse({
            'requirePin': true,
            'updatedAtUtc': '2026-12-10T08:00:00Z',
          });
        }
        if (options.path == '/api/customers/me/handover-pin' &&
            options.method == 'PUT') {
          pinPutCalls++;
          if (pinPutCalls == 1) {
            return _jsonResponse({
              'requirePin': false,
              'updatedAtUtc': '2026-12-12T08:00:00Z',
            });
          }
          return _jsonResponse(
            {'error': 'Setting updated elsewhere.'},
            statusCode: 409,
          );
        }
        return _jsonResponse({}, statusCode: 404);
      });

      final repo =
          CustomerOrdersRepositoryImpl(CustomerOrdersRemoteDatasource(dio));

      final page = await repo.listMyOrders(group: OrderGroup.inProgress);
      expect(page.items.single.status, OrderStatus.disputed);

      final tracking = await repo.getOrderTracking('ord-1');
      expect(tracking.customerPinRequired, isFalse);

      final completed = await repo.confirmReceipt('ord-1');
      expect(completed.status, OrderStatus.completed);
      await expectLater(
        () => repo.confirmReceipt('ord-1'),
        throwsA(isA<ConflictFailure>()),
      );

      await repo.createSupportTicket(
        orderId: 'ord-1',
        subject: 'Delivery question',
        description: 'Rider arrived late.',
      );
      expect(ticketBody, {
        'orderId': 'ord-1',
        'subject': 'Delivery question',
        'description': 'Rider arrived late.',
      });

      final pin = await repo.getHandoverPinSetting();
      expect(pin.requirePin, isTrue);

      final updatedPin = await repo.updateHandoverPinSetting(requirePin: false);
      expect(updatedPin.requirePin, isFalse);
      await expectLater(
        () => repo.updateHandoverPinSetting(requirePin: true),
        throwsA(isA<ConflictFailure>()),
      );
    });
  });

  group('NotificationRouteResolver customer routes & refresh', () {
    test('routes customer to exact order when orderId is set, else Orders tab',
        () {
      expect(
        NotificationRouteResolver.routeForTitle(
          'Out for delivery',
          UserRole.customer,
          orderId: 'ord-55',
        ),
        '/customer/orders/ord-55',
      );
      expect(
        NotificationRouteResolver.routeForPayload(
          {'title': 'Order accepted', 'orderId': 'ord-77'},
          UserRole.customer,
        ),
        '/customer/orders/ord-77',
      );
      for (final title
          in NotificationRouteResolver.customerOrderRefreshTitles) {
        expect(
          NotificationRouteResolver.routeForTitle(title, UserRole.customer),
          NotificationRouteResolver.customerOrdersRoute,
          reason: 'Title "$title" should open Customer Orders tab',
        );
        expect(
          NotificationRouteResolver.routeForTitle(title, UserRole.rider),
          isNull,
          reason: 'Rider must not get customer routes for "$title"',
        );
      }

      // Orders tab refresh (currentOrderId == null) refreshes for any customer order notification
      expect(
        shouldRefreshCustomerOrderForNotification(
          role: UserRole.customer,
          title: 'Cutting started',
          notificationOrderId: null,
        ),
        isTrue,
      );
      expect(
        shouldRefreshCustomerOrderForNotification(
          role: UserRole.customer,
          title: 'Anything',
          notificationOrderId: 'ord-9',
        ),
        isTrue,
      );
      expect(
        shouldRefreshCustomerOrderForNotification(
          role: UserRole.tailor,
          title: 'Cutting started',
          notificationOrderId: 'ord-9',
        ),
        isFalse,
      );
    });
  });

  test(
      'CustomerOrderDetailController re-fetches tracking when TripLocation arrives for an unknown tripId',
      () async {
    var trackingCalls = 0;
    var currentTracking = const OrderTracking(
      orderId: 'ord-1',
      orderStatus: 'OutForDelivery',
      trips: [],
    );
    final repo = _TrackingControllerRepo(
      detail: _detailFor(status: OrderStatus.outForDelivery),
      onGetTracking: () async {
        trackingCalls++;
        return currentTracking;
      },
    );
    final realtime = RealtimeNotificationService();
    addTearDown(realtime.dispose);

    final controller = CustomerOrderDetailController(
      orderId: 'ord-1',
      repository: repo,
      realtime: realtime,
      pollInterval: const Duration(seconds: 2),
      pollMaxDuration: const Duration(seconds: 60),
      trackingPollInterval: const Duration(hours: 1),
      appConfig: const AppConfig(apiBaseUrl: 'https://api.example'),
    );
    addTearDown(controller.dispose);

    await Future<void>.delayed(Duration.zero);
    await Future<void>.delayed(Duration.zero);
    expect(trackingCalls, 1);

    // New Delivery trip starts and emits TripLocation before next poll
    currentTracking = const OrderTracking(
      orderId: 'ord-1',
      orderStatus: 'OutForDelivery',
      trips: [
        TripTracking(
          tripId: 'trip-new',
          kind: TripKind.delivery,
          status: 'Assigned',
          stage: TripStage.headingToPickup,
          handoverCode: '8812',
          handovers: [],
        ),
      ],
    );
    realtime.emitTestEvent('TripLocation', {
      'orderId': 'ord-1',
      'tripId': 'trip-new',
      'kind': 'Delivery',
      'stage': 'HeadingToPickup',
      'recordedAtUtc': '2026-12-12T10:15:00Z',
    });
    await Future<void>.delayed(Duration.zero);
    await Future<void>.delayed(Duration.zero);

    expect(trackingCalls, 2);
    expect(controller.state.tracking?.trips.single.tripId, 'trip-new');
  });

  test(
      'CustomerOrderDetailController keeps polling on MaterialPickup/ReadyForPickup/OutForDelivery even before a trip is active, and stops otherwise',
      () async {
    for (final dispatchStatus in [
      OrderStatus.materialPickup,
      OrderStatus.readyForPickup,
      OrderStatus.outForDelivery,
    ]) {
      var calls = 0;
      final repo = _TrackingControllerRepo(
        detail: _detailFor(status: dispatchStatus),
        onGetTracking: () async {
          calls++;
          return OrderTracking(
            orderId: 'ord-1',
            orderStatus: dispatchStatus.apiValue,
            trips: const [],
          );
        },
      );
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);

      final controller = CustomerOrderDetailController(
        orderId: 'ord-1',
        repository: repo,
        realtime: realtime,
        pollInterval: const Duration(seconds: 2),
        pollMaxDuration: const Duration(seconds: 60),
        trackingPollInterval: const Duration(milliseconds: 25),
        appConfig: const AppConfig(apiBaseUrl: 'https://api.example'),
      );
      await Future<void>.delayed(const Duration(milliseconds: 90));
      expect(
        calls,
        greaterThan(1),
        reason: '${dispatchStatus.apiValue} should poll even with no trips yet',
      );
      controller.dispose();
    }

    // Non-dispatch status (Sewing) with no active trip does not keep polling
    var sewingCalls = 0;
    final sewingRepo = _TrackingControllerRepo(
      detail: _detailFor(status: OrderStatus.sewing),
      onGetTracking: () async {
        sewingCalls++;
        return const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'Sewing',
          trips: [],
        );
      },
    );
    final realtime2 = RealtimeNotificationService();
    addTearDown(realtime2.dispose);
    final sewingController = CustomerOrderDetailController(
      orderId: 'ord-1',
      repository: sewingRepo,
      realtime: realtime2,
      pollInterval: const Duration(seconds: 2),
      pollMaxDuration: const Duration(seconds: 60),
      trackingPollInterval: const Duration(milliseconds: 25),
      appConfig: const AppConfig(apiBaseUrl: 'https://api.example'),
    );
    await Future<void>.delayed(const Duration(milliseconds: 90));
    expect(sewingCalls, 1);
    sewingController.dispose();
  });
}

class _TrackingControllerRepo implements CustomerOrdersRepository {
  final CustomerOrderDetail detail;
  final Future<OrderTracking> Function() onGetTracking;

  _TrackingControllerRepo({
    required this.detail,
    required this.onGetTracking,
  });

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) async => detail;

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => OrderTimeline(
        orderId: orderId,
        title: detail.title,
        status: detail.status,
        priceMinor: detail.priceMinor,
        currency: detail.currency,
        requiresMaterialPickup: detail.requiresMaterialPickup,
        nextActions: detail.nextActions,
        events: detail.events,
      );

  @override
  Future<OrderTracking> getOrderTracking(String orderId) => onGetTracking();

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<OrderTimeline> confirmReceipt(String orderId) =>
      getOrderTimeline(orderId);

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}

  @override
  Future<HandoverPinSetting> getHandoverPinSetting() async =>
      const HandoverPinSetting(requirePin: true);

  @override
  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  }) async =>
      HandoverPinSetting(requirePin: requirePin);

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      getOrderTimeline(orderId);

  @override
  Future<PaymentCheckout> startPayment(String orderId) =>
      throw UnimplementedError();

  @override
  Future<PaymentResult> getPayment(String reference) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  }) =>
      getOrderTimeline(orderId);

  @override
  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) =>
      onGetTracking();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async =>
      OrderClaimResult(
        ticketId: 'tkt-1',
        orderId: orderId,
        orderStatus: OrderStatus.disputed,
      );
}
