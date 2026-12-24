import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/shared/widgets/photo_lightbox.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/earnings/domain/entities/earnings_entities.dart';
import 'package:tailorfit_mobile/features/earnings/domain/repositories/earnings_repository.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/pages/earnings_page.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/pages/payout_account_form_page.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/state/earnings_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/estimate_badge.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_realtime.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/repositories/tailor_orders_repository.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/pages/tailor_order_detail_page.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/pages/tailor_orders_page.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/state/tailor_orders_providers.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/repositories/tailor_studio_repository.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/state/tailor_studio_providers.dart';

class _FakeTailorOrdersRepository implements TailorOrdersRepository {
  List<OrderSummary> inProgressItems;
  OrderDetail detail;
  OrderTimeline timeline;
  OrderTracking? tracking;
  int detailLoadCount = 0;
  OrderTransitionRequest? lastTransitionRequest;
  Object? nextTransitionError;
  OrderTimeline? nextTransitionResult;

  _FakeTailorOrdersRepository({
    this.inProgressItems = const [],
    required this.detail,
    required this.timeline,
    this.tracking,
  });

  Object? photoUploadError;
  final List<OrderPhotoKind> uploadedKinds = [];
  String? fabricPhotoKey;

  @override
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) async {
    if (photoUploadError case final error?) throw error;
    uploadedKinds.add(kind);
    return 'orders/$orderId/${kind.name}/1.jpg';
  }

  @override
  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) async {
    fabricPhotoKey = photoKey;
    return nextTransitionResult ?? timeline;
  }

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    if (group == OrderGroup.inProgress) {
      return OrderPage(
        items: inProgressItems,
        page: 1,
        pageSize: pageSize,
        total: inProgressItems.length,
      );
    }
    return const OrderPage(items: [], page: 1, pageSize: 20, total: 0);
  }

  @override
  Future<OrderDetail> getOrderDetail(String orderId) async {
    detailLoadCount++;
    return detail;
  }

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    lastTransitionRequest = request;
    if (nextTransitionError != null) {
      final err = nextTransitionError!;
      nextTransitionError = null;
      throw err;
    }
    return nextTransitionResult ?? timeline;
  }

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async {
    return tracking ??
        OrderTracking(
          orderId: orderId,
          orderStatus: detail.status.apiValue,
          trips: const [],
        );
  }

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

class _StubStudioRepo implements TailorStudioRepository {
  @override
  Future<TailorProfile?> getMyProfile() async => null;
  @override
  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const TailorDesignPage(items: [], page: 1, pageSize: 20, total: 0);
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeEarningsRepository implements EarningsRepository {
  PayoutAccount? account;
  final List<PayoutBank> banks = const [
    PayoutBank(code: '058', name: 'GTBank'),
  ];
  final List<PayoutItem> payouts;
  final List<FabricInvoice> invoices;
  String? lastTicketOrderId;
  String? lastLocationHeader;

  _FakeEarningsRepository({
    this.account,
    this.payouts = const [],
    this.invoices = const [],
  });

  @override
  Future<PayoutAccount?> getPayoutAccount() async => account;

  @override
  Future<List<PayoutBank>> listBanks() async => banks;

  @override
  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  }) async {
    lastLocationHeader = locationHeader;
    account = PayoutAccount(
      bankCode: bankCode,
      bankName: 'GTBank',
      accountNumberMasked: '******6789',
      accountName: 'ADA OKEKE',
      currency: 'NGN',
      verifiedAtUtc: DateTime.utc(2026, 12, 10, 12),
      payableFromUtc: DateTime.utc(2026, 12, 11, 14),
    );
    return account!;
  }

  @override
  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      PayoutPage(
          items: payouts, page: 1, pageSize: pageSize, total: payouts.length);

  @override
  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      FabricInvoicePage(
        items: invoices,
        page: 1,
        pageSize: pageSize,
        total: invoices.length,
      );

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    lastTicketOrderId = orderId;
  }

  @override
  Future<TailorDebt> getTailorDebt() async => const TailorDebt(
        tailorUserId: 'tailor-1',
        owedMinor: 0,
        currency: 'NGN',
        entries: [],
      );
}

OrderDetail _makeDetail({
  OrderStatus status = OrderStatus.placed,
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
  String? notes = 'Make the collar crisp',
  bool isEstimate = true,
  Gender? gender,
  List<String> designPhotoUrls = const [],
  List<OrderStatus> nextActions = const [
    OrderStatus.accepted,
    OrderStatus.cancelled,
  ],
}) {
  return OrderDetail(
    orderId: 'ord-1',
    tailorId: 't-1',
    title: 'Ivory Silk Agbada',
    status: status,
    group: OrderGroup.inProgress,
    priceMinor: 8500000,
    currency: 'NGN',
    requiresMaterialPickup: deliveryMethod == DeliveryMethod.delivery,
    deliveryMethod: deliveryMethod,
    placedAtUtc: DateTime.utc(2026, 12, 10, 9),
    notes: notes,
    measurements: OrderMeasurements(
      versionId: 'v-2',
      setId: 's-1',
      gender: gender,
      number: 2,
      isEstimate: isEstimate,
      values: const MeasurementValues(chestCm: 100.0, waistCm: 82.0),
      notes: 'Relaxed sleeve fit',
    ),
    designPhotoUrls: designPhotoUrls,
    nextActions: nextActions,
    events: [
      OrderEvent(
        sequence: 1,
        toStatus: OrderStatus.placed,
        actor: OrderActor.customer,
        occurredAtUtc: DateTime.utc(2026, 12, 10, 9),
      ),
    ],
  );
}

OrderTimeline _makeTimeline({
  OrderStatus status = OrderStatus.placed,
  List<OrderStatus> nextActions = const [
    OrderStatus.accepted,
    OrderStatus.cancelled,
  ],
  OrderCollection? collection,
}) {
  return OrderTimeline(
    orderId: 'ord-1',
    title: 'Ivory Silk Agbada',
    status: status,
    priceMinor: 8500000,
    currency: 'NGN',
    requiresMaterialPickup: true,
    nextActions: nextActions,
    events: [
      OrderEvent(
        sequence: 1,
        toStatus: OrderStatus.placed,
        actor: OrderActor.customer,
        occurredAtUtc: DateTime.utc(2026, 12, 10, 9),
      ),
    ],
    collection: collection,
  );
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'Orders tab splits Placed into New with badge and others into In progress',
      (tester) async {
    final repo = _FakeTailorOrdersRepository(
      inProgressItems: [
        OrderSummary(
          orderId: 'ord-new',
          title: 'New Senator Set',
          status: OrderStatus.placed,
          group: OrderGroup.inProgress,
          priceMinor: 5000000,
          currency: 'NGN',
          placedAtUtc: DateTime.utc(2026, 12, 10, 10),
          updatedAtUtc: DateTime.utc(2026, 12, 10, 10),
        ),
        OrderSummary(
          orderId: 'ord-sewing',
          title: 'Bespoke Kaftan',
          status: OrderStatus.sewing,
          group: OrderGroup.inProgress,
          priceMinor: 6500000,
          currency: 'NGN',
          placedAtUtc: DateTime.utc(2026, 12, 9, 10),
          updatedAtUtc: DateTime.utc(2026, 12, 10, 11),
        ),
      ],
      detail: _makeDetail(),
      timeline: _makeTimeline(),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [tailorOrdersRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: Scaffold(body: TailorOrdersPage())),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('orders_new_count_badge')), findsOneWidget);
    expect(find.text('1'), findsOneWidget);
    expect(find.text('New Senator Set'), findsOneWidget);
    expect(find.text('Bespoke Kaftan'), findsNothing);

    await tester.tap(find.byKey(const Key('orders_segment_in_progress')));
    await tester.pumpAndSettle();

    expect(find.text('Bespoke Kaftan'), findsOneWidget);
    expect(find.text('New Senator Set'), findsNothing);
  });

  testWidgets(
      'Order detail shows the design photos the customer picked and the gender',
      (tester) async {
    Future<void> pump(OrderDetail detail) async {
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);
      await tester.pumpWidget(
        ProviderScope(
          key: UniqueKey(),
          overrides: [
            tailorOrdersRepositoryProvider.overrideWithValue(
              _FakeTailorOrdersRepository(
                detail: detail,
                timeline: _makeTimeline(),
              ),
            ),
            realtimeNotificationServiceProvider.overrideWithValue(realtime),
            tailorStudioRepositoryProvider.overrideWithValue(_StubStudioRepo()),
            tailorProfileProvider.overrideWith((ref) async => null),
          ],
          child: const MaterialApp(
            home: TailorOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();
    }

    await pump(
      _makeDetail(
        gender: Gender.female,
        designPhotoUrls: const [
          'https://photos.test/cover.jpg',
          'https://photos.test/back.jpg',
        ],
      ),
    );
    expect(find.text('What the customer picked'), findsOneWidget);
    final second = find.byKey(const Key('order_design_photo_1'));
    await tester.scrollUntilVisible(
      second,
      200,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.ensureVisible(second);
    await tester.pumpAndSettle();
    await tester.tap(second);
    await tester.pumpAndSettle();
    expect(find.byType(PhotoLightbox), findsOneWidget);
    await tester.tap(find.byType(CloseButton));
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(
      find.text('Gender: Female'),
      200,
      scrollable: find.byType(Scrollable).first,
    );

    await pump(_makeDetail());
    expect(find.byKey(const Key('order_design_photos_card')), findsNothing);
    await tester.scrollUntilVisible(
      find.text('Gender: not given yet'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
  });

  testWidgets(
      'Order detail renders only nextActions buttons, requires decline reason, and reloads on 409',
      (tester) async {
    final repo = _FakeTailorOrdersRepository(
      detail: _makeDetail(
        status: OrderStatus.placed,
        nextActions: const [OrderStatus.accepted, OrderStatus.cancelled],
      ),
      timeline: _makeTimeline(
        status: OrderStatus.placed,
        nextActions: const [OrderStatus.accepted, OrderStatus.cancelled],
      ),
    );
    final realtime = RealtimeNotificationService();
    addTearDown(realtime.dispose);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          tailorOrdersRepositoryProvider.overrideWithValue(repo),
          realtimeNotificationServiceProvider.overrideWithValue(realtime),
          tailorStudioRepositoryProvider.overrideWithValue(_StubStudioRepo()),
          tailorProfileProvider.overrideWith((ref) async => null),
        ],
        child: MaterialApp(
          home: TailorOrderDetailPage(
            orderId: 'ord-1',
            nowProvider: () => DateTime.utc(2026, 12, 10, 12),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Only Accept and Decline appear — never Start cutting or Ready
    expect(find.byKey(const Key('order_action_Accepted')), findsOneWidget);
    expect(find.byKey(const Key('order_action_Cancelled')), findsOneWidget);
    expect(find.byKey(const Key('order_action_Cutting')), findsNothing);
    expect(find.byKey(const Key('order_action_ReadyForPickup')), findsNothing);

    // Decline requires a reason
    await tester.scrollUntilVisible(
      find.byKey(const Key('order_action_Cancelled')),
      200,
    );
    await tester.tap(find.byKey(const Key('order_action_Cancelled')));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('submit_reason_transition_button')));
    await tester.pumpAndSettle();
    expect(find.text('Please provide a reason.'), findsOneWidget);

    // Quick pick fills reason; 409 reloads detail + timeline and shows server message
    final loadsBefore = repo.detailLoadCount;
    repo.nextTransitionError =
        const ConflictFailure('Order already changed by customer.');
    await tester.tap(find.text('Fully booked'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('submit_reason_transition_button')));
    await tester.pumpAndSettle();

    expect(repo.lastTransitionRequest?.reason, 'Fully booked');
    expect(repo.detailLoadCount, greaterThan(loadsBefore));
    expect(find.text('Order already changed by customer.'), findsOneWidget);
  });

  for (final codeRequired in [true, false]) {
    testWidgets(
        'Recording a collection ${codeRequired ? 'needs' : "doesn't need"} the customer code',
        (tester) async {
      final repo = _FakeTailorOrdersRepository(
        detail: _makeDetail(
          status: OrderStatus.readyForPickup,
          deliveryMethod: DeliveryMethod.selfPickup,
          nextActions: const [OrderStatus.delivered],
        ),
        timeline: _makeTimeline(
          status: OrderStatus.readyForPickup,
          nextActions: const [OrderStatus.delivered],
          collection: OrderCollection(codeRequired: codeRequired),
        ),
      );
      final realtime = RealtimeNotificationService();
      addTearDown(realtime.dispose);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider.overrideWithValue(realtime),
            tailorStudioRepositoryProvider.overrideWithValue(_StubStudioRepo()),
            tailorProfileProvider.overrideWith((ref) async => null),
          ],
          child: const MaterialApp(
            home: TailorOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();
      final action = find.byKey(const Key('order_action_Delivered'));
      await tester.scrollUntilVisible(action, 200);
      await tester.tap(action);
      await tester.pumpAndSettle();

      if (!codeRequired) {
        expect(find.byKey(const Key('collection_code_field')), findsNothing);
        await tester.tap(find.byKey(const Key('confirm_transition_button')));
        await tester.pumpAndSettle();
        expect(repo.lastTransitionRequest?.toJson(), {'to': 'Delivered'});
        return;
      }

      final field = find.byKey(const Key('collection_code_field'));
      final submit = find.byKey(const Key('submit_collection_code_button'));
      await tester.enterText(field, '12');
      await tester.tap(submit);
      await tester.pumpAndSettle();
      expect(find.text('Enter all 4 digits.'), findsOneWidget);
      expect(repo.lastTransitionRequest, isNull);

      repo.nextTransitionError =
          const ValidationFailure("That code doesn't match. 4 tries left.");
      await tester.enterText(field, '1234');
      await tester.tap(submit);
      await tester.pumpAndSettle();
      expect(
        find.text("That code doesn't match. 4 tries left."),
        findsOneWidget,
      );

      await tester.enterText(field, '0427');
      await tester.tap(submit);
      await tester.pumpAndSettle();
      expect(field, findsNothing);
      expect(repo.lastTransitionRequest?.toJson(), {
        'to': 'Delivered',
        'collectionCode': '0427',
      });
    });
  }

  testWidgets('Completion date picker enforces after-today and 365-day limits',
      (tester) async {
    final fixedNow = DateTime(2026, 12, 10, 12);
    final repo = _FakeTailorOrdersRepository(
      detail: _makeDetail(
        status: OrderStatus.materialReceived,
        nextActions: const [OrderStatus.timelineIssued],
      ),
      timeline: _makeTimeline(
        status: OrderStatus.materialReceived,
        nextActions: const [OrderStatus.timelineIssued],
      ),
    );
    final realtime = RealtimeNotificationService();
    addTearDown(realtime.dispose);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          tailorOrdersRepositoryProvider.overrideWithValue(repo),
          realtimeNotificationServiceProvider.overrideWithValue(realtime),
          tailorStudioRepositoryProvider.overrideWithValue(_StubStudioRepo()),
          tailorProfileProvider.overrideWith((ref) async => null),
        ],
        child: MaterialApp(
          home: TailorOrderDetailPage(
            orderId: 'ord-1',
            nowProvider: () => fixedNow,
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.scrollUntilVisible(
      find.byKey(const Key('order_action_TimelineIssued')),
      200,
    );
    await tester.tap(find.byKey(const Key('order_action_TimelineIssued')));
    await tester.pumpAndSettle();

    expect(
      find.text('Allowed range: 11 Dec 2026 to 10 Dec 2027'),
      findsOneWidget,
    );
    await tester.tap(find.byKey(const Key('confirm_completion_date_button')));
    await tester.pumpAndSettle();

    expect(repo.lastTransitionRequest?.to, OrderStatus.timelineIssued);
    expect(repo.lastTransitionRequest?.completionDate, DateTime(2026, 12, 17));
  });

  testWidgets(
      'Note card hidden when empty, EstimateBadge + handover code shown & ETA updates live',
      (tester) async {
    final fixedNow = DateTime.utc(2026, 12, 10, 12, 0);
    final repo = _FakeTailorOrdersRepository(
      detail: _makeDetail(
        status: OrderStatus.materialPickup,
        deliveryMethod: DeliveryMethod.delivery,
        notes: '   ',
        isEstimate: true,
        nextActions: const [],
      ),
      timeline: _makeTimeline(
        status: OrderStatus.materialPickup,
        nextActions: const [],
      ),
      tracking: OrderTracking(
        orderId: 'ord-1',
        orderStatus: 'MaterialPickup',
        trips: [
          TripTracking(
            tripId: 'trip-1',
            kind: TripKind.materialPickup,
            status: 'Assigned',
            stage: TripStage.headingToDropoff,
            handoverCode: '4821',
            eta: TripEta(
              toward: 'Dropoff',
              distanceMeters: 2000,
              durationSeconds: 360,
              arrivesAtUtc: fixedNow.add(const Duration(minutes: 6)),
              source: 'Route',
            ),
            handovers: const [],
          ),
        ],
      ),
    );
    final realtime = RealtimeNotificationService();
    addTearDown(realtime.dispose);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          tailorOrdersRepositoryProvider.overrideWithValue(repo),
          realtimeNotificationServiceProvider.overrideWithValue(realtime),
          tailorStudioRepositoryProvider.overrideWithValue(_StubStudioRepo()),
          tailorProfileProvider.overrideWith((ref) async => null),
        ],
        child: MaterialApp(
          home: TailorOrderDetailPage(
            orderId: 'ord-1',
            nowProvider: () => fixedNow,
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Note card is hidden when notes are blank
    expect(find.byKey(const Key('customer_note_card')), findsNothing);

    // Handover code card and initial ETA are visible
    expect(find.text('Your handover code: 4821'), findsOneWidget);
    expect(find.text('Rider arrives in about 6 min'), findsOneWidget);

    // Live SignalR TripLocation event updates ETA
    realtime.emitTestEvent('TripLocation', {
      'orderId': 'ord-1',
      'tripId': 'trip-1',
      'kind': 'MaterialPickup',
      'stage': 'HeadingToDropoff',
      'recordedAtUtc': fixedNow.toIso8601String(),
      'eta': {
        'toward': 'Dropoff',
        'distanceMeters': 800,
        'durationSeconds': 120,
        'arrivesAtUtc':
            fixedNow.add(const Duration(minutes: 2)).toIso8601String(),
        'source': 'Route',
      },
    });
    await tester.pumpAndSettle();
    expect(find.text('Rider arrives in about 2 min'), findsOneWidget);

    // Estimate badge and disclaimer visible on measurement sheet
    await tester.scrollUntilVisible(
      find.byType(EstimateBadge),
      200,
    );
    expect(find.byType(EstimateBadge), findsOneWidget);
    expect(
      find.textContaining(
        'From a body scan estimate. Check key measurements at fitting.',
      ),
      findsOneWidget,
    );
  });

  testWidgets(
      'Earnings tab shows payout account, cooling-off notice, payouts, and fabric invoices',
      (tester) async {
    String? openedOrderId;
    final repo = _FakeEarningsRepository(
      account: PayoutAccount(
        bankCode: '058',
        bankName: 'GTBank',
        accountNumberMasked: '******6789',
        accountName: 'ADA OKEKE',
        currency: 'NGN',
        verifiedAtUtc: DateTime.utc(2026, 12, 10, 12),
        payableFromUtc: DateTime.utc(2026, 12, 11, 14),
      ),
      payouts: [
        PayoutItem(
          payoutId: 'pay-1',
          userId: 'u-1',
          kind: 'Tailor',
          purpose: PayoutPurpose.tailorAdvance,
          orderId: 'ord-42',
          amountMinor: 5000000,
          currency: 'NGN',
          status: PayoutStatus.paid,
          attempts: 1,
          createdAtUtc: DateTime.utc(2026, 12, 10),
        ),
      ],
      invoices: [
        FabricInvoice(
          invoiceId: 'FDI-999',
          orderId: 'ord-42',
          userId: 'u-1',
          liableParty: 'Tailor',
          amountMinor: 1200000,
          paidMinor: 0,
          outstandingMinor: 1200000,
          currency: 'NGN',
          status: FabricInvoiceStatus.unpaid,
          reason: 'Tear during cutting',
          agreementVersion: '2026-12-10',
          agreementAcceptedAtUtc: DateTime.utc(2026, 12, 1),
          issuedAtUtc: DateTime.utc(2026, 12, 10),
          dueAtUtc: DateTime.utc(2026, 12, 24),
        ),
      ],
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          earningsRepositoryProvider.overrideWithValue(repo),
          passiveLocationReaderProvider.overrideWithValue(() async => null),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: EarningsPage(onOpenOrder: (id) => openedOrderId = id),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('GTBank'), findsOneWidget);
    expect(find.text('Advance when the fabric arrived'), findsOneWidget);

    await tester.tap(find.byKey(const Key('payout_row_pay-1')));
    expect(openedOrderId, 'ord-42');

    await tester.scrollUntilVisible(
      find.byKey(const Key('fabric_invoice_card_FDI-999')),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.textContaining('FDI-999'), findsWidgets);
    expect(
      find.textContaining(
        'Under the Fabric Care and Liability Agreement v2026-12-10',
      ),
      findsOneWidget,
    );

    // Payout account form displays cooling-off notice
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          earningsRepositoryProvider.overrideWithValue(repo),
          passiveLocationReaderProvider
              .overrideWithValue(() async => '9.05,7.49'),
        ],
        child: const MaterialApp(home: PayoutAccountFormPage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.text(
        "For your safety we'll email you, and payouts wait 24 hours before going to a new account.",
      ),
      findsOneWidget,
    );
  });
}
