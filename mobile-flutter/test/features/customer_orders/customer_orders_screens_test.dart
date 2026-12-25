import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/handover_pin_setting.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/payment_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_orders_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/delivery_code_setting_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_realtime.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

class _FakeCustomerOrdersRepo implements CustomerOrdersRepository {
  Map<OrderGroup, List<OrderSummary>> ordersByGroup;
  Object? listError;
  CustomerOrderDetail? detail;
  OrderTimeline? timeline;
  OrderTracking? tracking;
  HandoverPinSetting pinSetting;
  Object? confirmReceiptError;
  Object? transitionError;
  Object? updatePinError;
  bool confirmReceiptCalled = false;
  OrderTransitionRequest? lastTransition;
  ({String orderId, String subject, String description})? lastTicket;
  bool? lastPinUpdate;
  int detailLoadCount = 0;
  int pinLoadCount = 0;

  _FakeCustomerOrdersRepo({
    this.ordersByGroup = const {},
    this.listError,
    this.detail,
    this.timeline,
    this.tracking,
    this.pinSetting = const HandoverPinSetting(requirePin: true),
  });

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    if (listError != null) throw listError!;
    final items = ordersByGroup[group ?? OrderGroup.inProgress] ?? const [];
    return OrderPage(
      items: items,
      page: page,
      pageSize: pageSize,
      total: items.length,
    );
  }

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) async {
    detailLoadCount++;
    return detail!;
  }

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline!;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async =>
      tracking ??
      OrderTracking(
        orderId: orderId,
        orderStatus: detail?.status.apiValue ?? 'Placed',
        trips: const [],
      );

  @override
  Future<OrderTimeline> confirmReceipt(String orderId) async {
    confirmReceiptCalled = true;
    if (confirmReceiptError != null) {
      final err = confirmReceiptError!;
      confirmReceiptError = null;
      throw err;
    }
    timeline = OrderTimeline(
      orderId: orderId,
      title: timeline!.title,
      status: OrderStatus.completed,
      priceMinor: timeline!.priceMinor,
      currency: timeline!.currency,
      requiresMaterialPickup: timeline!.requiresMaterialPickup,
      nextActions: const [],
      events: timeline!.events,
    );
    detail = detail!.withTimeline(timeline!);
    return timeline!;
  }

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    lastTransition = request;
    if (transitionError != null) {
      final err = transitionError!;
      transitionError = null;
      throw err;
    }
    timeline = OrderTimeline(
      orderId: orderId,
      title: timeline!.title,
      status: request.to,
      priceMinor: timeline!.priceMinor,
      currency: timeline!.currency,
      requiresMaterialPickup: timeline!.requiresMaterialPickup,
      nextActions: const [],
      events: [
        ...timeline!.events,
        OrderEvent(
          sequence: timeline!.events.length + 1,
          fromStatus: timeline!.status,
          toStatus: request.to,
          actor: OrderActor.customer,
          reason: request.reason,
          occurredAtUtc: DateTime.utc(2026, 12, 12, 12),
        ),
      ],
    );
    detail = detail!.withTimeline(timeline!);
    return timeline!;
  }

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    lastTicket = (orderId: orderId, subject: subject, description: description);
  }

  @override
  Future<HandoverPinSetting> getHandoverPinSetting() async {
    pinLoadCount++;
    return pinSetting;
  }

  @override
  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  }) async {
    lastPinUpdate = requirePin;
    if (updatePinError != null) {
      final err = updatePinError!;
      updatePinError = null;
      throw err;
    }
    pinSetting = HandoverPinSetting(requirePin: requirePin);
    return pinSetting;
  }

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
      throw UnimplementedError();

  @override
  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}

OrderSummary _summary(
  String id,
  String title,
  OrderStatus status,
  OrderGroup group,
) {
  return OrderSummary(
    orderId: id,
    title: title,
    status: status,
    group: group,
    priceMinor: 4500000,
    currency: 'NGN',
    completionDate: DateTime.utc(2026, 12, 24),
    placedAtUtc: DateTime.utc(2026, 12, 10),
    updatedAtUtc: DateTime.utc(2026, 12, 11),
  );
}

CustomerOrderDetail _detail({
  OrderStatus status = OrderStatus.outForDelivery,
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
  bool requiresMaterialPickup = true,
  List<OrderStatus> nextActions = const [],
  List<OrderEvent> events = const [],
  OrderLengths? lengths,
}) {
  return CustomerOrderDetail(
    orderId: 'ord-1',
    designId: 'des-1',
    tailorId: 't-1',
    title: 'Royal Oxblood Agbada',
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
    completionDate: DateTime.utc(2026, 12, 24),
    placedAtUtc: DateTime.utc(2026, 12, 10),
    deliveryAddress: const OrderAddress(
      line: '18 Berkley Street',
      city: 'Lagos',
      region: 'Lagos',
      countryCode: 'NG',
      phoneNumber: '+2348012345678',
      latitude: 6.4791,
      longitude: 3.3821,
    ),
    materialPickupAddress: const OrderAddress(
      line: '18 Berkley Street',
      city: 'Lagos',
      region: 'Lagos',
      countryCode: 'NG',
      phoneNumber: '+2348012345678',
      latitude: 6.4791,
      longitude: 3.3821,
    ),
    nextActions: nextActions,
    events: events,
    lengths: lengths,
  );
}

OrderTimeline _timeline({
  OrderStatus status = OrderStatus.outForDelivery,
  bool requiresMaterialPickup = true,
  List<OrderStatus> nextActions = const [],
  List<OrderEvent> events = const [],
  OrderCollection? collection,
}) {
  return OrderTimeline(
    orderId: 'ord-1',
    title: 'Royal Oxblood Agbada',
    status: status,
    priceMinor: 4500000,
    currency: 'NGN',
    requiresMaterialPickup: requiresMaterialPickup,
    completionDate: DateTime.utc(2026, 12, 24),
    nextActions: nextActions,
    events: events,
    collection: collection,
  );
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('CustomerOrdersPage widget tests', () {
    testWidgets(
        'shows Active (including Disputed and Rework), Completed and Cancelled segments',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        ordersByGroup: {
          OrderGroup.inProgress: [
            _summary(
              'ord-1',
              'Disputed Kaftan',
              OrderStatus.disputed,
              OrderGroup.inProgress,
            ),
            _summary(
              'ord-2',
              'Rework Agbada',
              OrderStatus.rework,
              OrderGroup.inProgress,
            ),
          ],
          OrderGroup.completed: [
            _summary(
              'ord-3',
              'Completed Suit',
              OrderStatus.completed,
              OrderGroup.completed,
            ),
          ],
          OrderGroup.cancelled: [
            _summary(
              'ord-4',
              'Cancelled Senator',
              OrderStatus.cancelled,
              OrderGroup.cancelled,
            ),
          ],
        },
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
          ],
          child: const MaterialApp(home: Scaffold(body: CustomerOrdersPage())),
        ),
      );
      await tester.pumpAndSettle();

      // Active segment displays Disputed and Rework orders
      expect(find.text('Disputed Kaftan'), findsOneWidget);
      expect(find.text('Rework Agbada'), findsOneWidget);
      expect(find.text('On hold'), findsOneWidget);
      expect(find.text('Changes requested'), findsOneWidget);
      expect(find.text('Expected 24 Dec 2026'), findsNWidgets(2));

      // Switch to Completed
      await tester
          .tap(find.byKey(const Key('customer_orders_segment_completed')));
      await tester.pumpAndSettle();
      expect(find.text('Completed Suit'), findsOneWidget);

      // Switch to Cancelled
      await tester
          .tap(find.byKey(const Key('customer_orders_segment_cancelled')));
      await tester.pumpAndSettle();
      expect(find.text('Cancelled Senator'), findsOneWidget);
    });

    testWidgets('shows offline error state with retry when offline',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        listError: const NetworkFailure(),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
          ],
          child: const MaterialApp(home: Scaffold(body: CustomerOrdersPage())),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('You appear to be offline'), findsOneWidget);
    });
  });

  group(
      'CustomerOrderDetailPage stepper, tracking, PIN and post-delivery tests',
      () {
    Widget buildDetailApp({
      required _FakeCustomerOrdersRepo repo,
      RealtimeNotificationService? realtime,
    }) {
      final router = GoRouter(
        initialLocation: '/customer/orders/ord-1',
        routes: [
          GoRoute(
            path: '/customer/orders/:orderId',
            builder: (_, state) => CustomerOrderDetailPage(
              orderId: state.pathParameters['orderId']!,
            ),
          ),
          GoRoute(
            path: '/customer/delivery-code',
            builder: (_, __) => const DeliveryCodeSettingPage(),
          ),
        ],
      );

      return ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
          customerOrdersRepositoryProvider.overrideWithValue(repo),
          if (realtime != null)
            realtimeNotificationServiceProvider.overrideWithValue(realtime),
          customerTrackingPollIntervalProvider
              .overrideWithValue(const Duration(hours: 1)),
        ],
        child: MaterialApp.router(routerConfig: router),
      );
    }

    testWidgets('garment length follows the unit the customer chose',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        detail: _detail(
          status: OrderStatus.placed,
          lengths:
              const OrderLengths(topHem: HemLevel.knee, topLengthCm: 101.6),
        ),
        timeline: _timeline(status: OrderStatus.placed),
      );
      await tester.pumpWidget(buildDetailApp(repo: repo));
      await tester.pumpAndSettle();
      expect(find.textContaining('about 101.6 cm'), findsOneWidget);

      ProviderScope.containerOf(
        tester.element(find.byType(CustomerOrderDetailPage)),
      ).read(measurementUnitProvider.notifier).state = MeasurementUnit.inches;
      await tester.pumpAndSettle();

      expect(find.textContaining('about 40 in'), findsOneWidget);
    });

    testWidgets(
        'renders delivery stepper, live TripLocation update, stale state, null coords, and handover code card',
        (tester) async {
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);

      final repo = _FakeCustomerOrdersRepo(
        detail: _detail(
          status: OrderStatus.outForDelivery,
          deliveryMethod: DeliveryMethod.delivery,
          requiresMaterialPickup: true,
          events: [
            OrderEvent(
              sequence: 1,
              toStatus: OrderStatus.placed,
              actor: OrderActor.customer,
              occurredAtUtc: DateTime.utc(2026, 12, 10, 9),
            ),
            OrderEvent(
              sequence: 2,
              fromStatus: OrderStatus.placed,
              toStatus: OrderStatus.materialReceived,
              actor: OrderActor.tailor,
              occurredAtUtc: DateTime.utc(2026, 12, 11, 10),
            ),
          ],
        ),
        timeline: _timeline(
          status: OrderStatus.outForDelivery,
          requiresMaterialPickup: true,
          events: [
            OrderEvent(
              sequence: 1,
              toStatus: OrderStatus.placed,
              actor: OrderActor.customer,
              occurredAtUtc: DateTime.utc(2026, 12, 10, 9),
            ),
            OrderEvent(
              sequence: 2,
              fromStatus: OrderStatus.placed,
              toStatus: OrderStatus.materialReceived,
              actor: OrderActor.tailor,
              occurredAtUtc: DateTime.utc(2026, 12, 11, 10),
            ),
          ],
        ),
        tracking: OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'OutForDelivery',
          customerPinRequired: true,
          trips: [
            TripTracking(
              tripId: 'trip-1',
              kind: TripKind.delivery,
              status: 'PickedUp',
              stage: TripStage.headingToDropoff,
              riderVehicleType: 'Bike',
              handoverCode: '4821',
              riderLocation: RiderLocation(
                latitude: 6.45,
                longitude: 3.39,
                recordedAtUtc: DateTime.now().toUtc().subtract(
                      const Duration(seconds: 35),
                    ),
                ageSeconds: 35,
                isStale: true,
              ),
              eta: TripEta(
                toward: 'Dropoff',
                distanceMeters: 2400,
                durationSeconds: 480,
                arrivesAtUtc:
                    DateTime.now().toUtc().add(const Duration(minutes: 8)),
                source: 'Estimate',
              ),
              handovers: const [],
            ),
          ],
        ),
      );

      await tester.pumpWidget(buildDetailApp(repo: repo, realtime: realtime));
      await tester.pumpAndSettle();

      // Stage, vehicle, stale badge, ETA, handover code
      expect(find.text('Rider bringing it to you'), findsOneWidget);
      expect(find.text('Bike'), findsOneWidget);
      expect(find.text('Last seen 35s ago'), findsOneWidget);
      expect(find.textContaining('2.4 km'), findsOneWidget);
      expect(find.textContaining('estimated'), findsOneWidget);
      expect(find.text('Your code for the rider: 4821'), findsOneWidget);
      expect(
        find.text(
          'Read it out in person only. Never share it by message or phone.',
        ),
        findsOneWidget,
      );

      // Emit live SignalR TripLocation with fresh coordinates -> clears stale badge & updates ETA
      realtime.emitTestEvent('TripLocation', {
        'orderId': 'ord-1',
        'tripId': 'trip-1',
        'kind': 'Delivery',
        'stage': 'HeadingToDropoff',
        'latitude': 6.47,
        'longitude': 3.385,
        'recordedAtUtc': DateTime.now().toUtc().toIso8601String(),
        'eta': {
          'toward': 'Dropoff',
          'distanceMeters': 1100,
          'durationSeconds': 180,
          'arrivesAtUtc': DateTime.now()
              .toUtc()
              .add(const Duration(minutes: 3))
              .toIso8601String(),
          'source': 'Route',
        },
      });
      await tester.pumpAndSettle();

      expect(find.text('Last seen 35s ago'), findsNothing);
      expect(find.textContaining('1.1 km'), findsOneWidget);

      // Emit TripLocation with null coordinates -> updates ETA only
      realtime.emitTestEvent('TripLocation', {
        'orderId': 'ord-1',
        'tripId': 'trip-1',
        'kind': 'Delivery',
        'stage': 'HeadingToDropoff',
        'latitude': null,
        'longitude': null,
        'recordedAtUtc': DateTime.now().toUtc().toIso8601String(),
        'eta': {
          'toward': 'Dropoff',
          'distanceMeters': 500,
          'durationSeconds': 60,
          'arrivesAtUtc': DateTime.now()
              .toUtc()
              .add(const Duration(minutes: 1))
              .toIso8601String(),
          'source': 'Route',
        },
      });
      await tester.pumpAndSettle();
      expect(find.textContaining('0.5 km'), findsOneWidget);

      // Post-fabric non-cancellable notice shown when tailor has fabric
      await tester.scrollUntilVisible(
        find.byKey(const Key('order_cannot_cancel_notice')),
        250,
        scrollable: find.byType(Scrollable).first,
      );
      expect(
        find.text(
          "This order can't be cancelled any more (you agreed to this at checkout)",
        ),
        findsOneWidget,
      );
    });

    testWidgets('shows PIN-off banner with link to Delivery code setting',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        detail: _detail(status: OrderStatus.outForDelivery),
        timeline: _timeline(status: OrderStatus.outForDelivery),
        tracking: const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'OutForDelivery',
          customerPinRequired: false,
          trips: [
            TripTracking(
              tripId: 'trip-1',
              kind: TripKind.delivery,
              status: 'PickedUp',
              stage: TripStage.headingToDropoff,
              handovers: [],
            ),
          ],
        ),
      );

      await tester.pumpWidget(buildDetailApp(repo: repo));
      await tester.pumpAndSettle();

      expect(
        find.text('No code needed. You turned delivery codes off.'),
        findsOneWidget,
      );
      await tester.tap(find.byKey(const Key('pin_off_settings_link')));
      await tester.pumpAndSettle();
      expect(find.text('Require delivery code'), findsOneWidget);
    });

    testWidgets('shows the collection code, or that codes are off',
        (tester) async {
      for (final (collection, visible, hidden) in const [
        (
          OrderCollection(codeRequired: true, code: '0427'),
          'collection_code_card',
          'collection_code_off_banner',
        ),
        (
          OrderCollection(codeRequired: false),
          'collection_code_off_banner',
          'collection_code_card',
        ),
      ]) {
        final repo = _FakeCustomerOrdersRepo(
          detail: _detail(
            status: OrderStatus.readyForPickup,
            deliveryMethod: DeliveryMethod.selfPickup,
          ),
          timeline: _timeline(
            status: OrderStatus.readyForPickup,
            collection: collection,
          ),
        );
        await tester.pumpWidget(const SizedBox());
        await tester.pumpWidget(buildDetailApp(repo: repo));
        await tester.pumpAndSettle();
        expect(find.byKey(Key(visible)), findsOneWidget);
        expect(find.byKey(Key(hidden)), findsNothing);
        expect(
          find.text('Your collection code: 0427'),
          collection.codeRequired ? findsOneWidget : findsNothing,
        );
      }
    });

    testWidgets(
        'renders self-pickup stepper with Collected and no-fabric-pickup stepper without fabric steps',
        (tester) async {
      final selfPickupRepo = _FakeCustomerOrdersRepo(
        detail: _detail(
          status: OrderStatus.delivered,
          deliveryMethod: DeliveryMethod.selfPickup,
          requiresMaterialPickup: true,
        ),
        timeline: _timeline(
          status: OrderStatus.delivered,
          requiresMaterialPickup: true,
        ),
      );

      await tester.pumpWidget(buildDetailApp(repo: selfPickupRepo));
      await tester.pumpAndSettle();

      await tester.scrollUntilVisible(
        find.byKey(const Key('customer_order_stepper_card')),
        250,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.text('Collected'), findsAtLeastNWidgets(1));
      expect(find.text('Fabric collected'), findsNothing);
      expect(find.text('On the way'), findsNothing);

      // Delivery without fabric pickup
      final noFabricRepo = _FakeCustomerOrdersRepo(
        detail: _detail(
          status: OrderStatus.sewing,
          deliveryMethod: DeliveryMethod.delivery,
          requiresMaterialPickup: false,
        ),
        timeline: _timeline(
          status: OrderStatus.sewing,
          requiresMaterialPickup: false,
        ),
      );
      await tester.pumpWidget(buildDetailApp(repo: noFabricRepo));
      await tester.pumpAndSettle();
      expect(find.text('Fabric collected'), findsNothing);
      expect(find.text('Being made'), findsOneWidget);
      expect(find.text('Sewing'), findsOneWidget);
    });

    testWidgets(
        'confirm receipt and ask for changes handle 409 conflict by reloading, and rating slot stays hidden',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        detail: _detail(
          status: OrderStatus.delivered,
          nextActions: const [OrderStatus.rework, OrderStatus.disputed],
        ),
        timeline: _timeline(
          status: OrderStatus.delivered,
          nextActions: const [OrderStatus.rework, OrderStatus.disputed],
        ),
      );
      repo.confirmReceiptError =
          const ConflictFailure('Order already updated.');

      await tester.pumpWidget(buildDetailApp(repo: repo));
      await tester.pumpAndSettle();

      expect(
        find.text(
          "If you don't respond, the order completes by itself after 3 days.",
        ),
        findsOneWidget,
      );
      final loadsBefore = repo.detailLoadCount;

      // Tap "I've got it, all good" -> confirm dialog -> 409 triggers reload
      await tester.tap(find.byKey(const Key('confirm_receipt_button')));
      await tester.pumpAndSettle();
      expect(
        find.text('This releases payment to your tailor.'),
        findsOneWidget,
      );
      await tester.tap(find.byKey(const Key('confirm_receipt_dialog_button')));
      await tester.pumpAndSettle();

      expect(repo.confirmReceiptCalled, isTrue);
      expect(repo.detailLoadCount, greaterThan(loadsBefore));

      // Ask for changes -> 409 triggers reload too
      repo.transitionError = const ConflictFailure('Order changed meanwhile.');
      final loadsBeforeRework = repo.detailLoadCount;
      await tester.tap(find.byKey(const Key('ask_for_changes_button')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('rework_reason_field')),
        'Adjust shoulder fit',
      );
      await tester.tap(find.byKey(const Key('confirm_rework_button')));
      await tester.pumpAndSettle();

      expect(repo.lastTransition?.to, OrderStatus.rework);
      expect(repo.lastTransition?.reason, 'Adjust shoulder fit');
      expect(repo.detailLoadCount, greaterThan(loadsBeforeRework));

      // Confirm receipt succeeds -> Completed -> rating slot stays hidden (flag off)
      await tester.tap(find.byKey(const Key('confirm_receipt_button')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('confirm_receipt_dialog_button')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('rate_order_slot')), findsNothing);
    });
  });

  group('DeliveryCodeSettingPage widget tests', () {
    testWidgets(
        'turning delivery codes off requires confirmation and handles 409 reload',
        (tester) async {
      final repo = _FakeCustomerOrdersRepo(
        pinSetting: const HandoverPinSetting(requirePin: true),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
          ],
          child: const MaterialApp(home: DeliveryCodeSettingPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.textContaining("Your tailor's handovers with riders always need a code"),
        findsOneWidget,
      );

      // Tapping switch to turn off opens confirm dialog
      await tester.tap(find.byKey(const Key('delivery_code_switch')));
      await tester.pumpAndSettle();
      expect(
        find.text(
          "Riders can hand over, and your tailor can mark an order as collected, without a code. We'll email you to confirm.",
        ),
        findsOneWidget,
      );

      await tester.tap(
        find.byKey(const Key('confirm_disable_delivery_code_button')),
      );
      await tester.pumpAndSettle();

      expect(repo.lastPinUpdate, isFalse);

      // 409 conflict reloads from server
      repo.updatePinError = const ConflictFailure('Changed elsewhere');
      final loadsBefore = repo.pinLoadCount;
      await tester.tap(find.byKey(const Key('delivery_code_switch')));
      await tester.pumpAndSettle();
      expect(repo.pinLoadCount, greaterThan(loadsBefore));
    });
  });
}
