import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/camera_photo_picker.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_realtime.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/manual_measurement_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_provider.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/repositories/rider_repository.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_trip_stepper.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_handover_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_profile_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/widgets/goods_to_pass_on_card.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/datasources/tailor_orders_remote_datasource.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/repositories/tailor_orders_repository.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/pages/tailor_order_detail_page.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/state/tailor_orders_providers.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _NoRealtime extends RealtimeNotificationService {
  @override
  Stream<Map<String, dynamic>> onEvent(String eventName) =>
      const Stream<Map<String, dynamic>>.empty();
}

class _SignedIn extends AuthController {
  final UserRole role;
  _SignedIn(this.role);

  @override
  AuthState build() => AuthState(
        status: AuthStatus.authenticated,
        session: AuthSession(
          userId: 'user-1',
          email: 'test@tailorfit.ng',
          role: role,
          accessToken: 'tok',
          refreshToken: 'ref',
          accessTokenExpiresAtUtc: DateTime.utc(2030),
        ),
      );
}

class _NoNotifications extends StateNotifier<NotificationsState>
    implements NotificationsController {
  _NoNotifications() : super(const NotificationsState());

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

final _photo = (
  bytes: Uint8List.fromList(const [1, 2, 3]),
  contentType: 'image/jpeg',
);

class _TailorRepo extends Fake implements TailorOrdersRepository {
  OrderTimeline timeline;
  final OrderMeasurements? measurements;
  final DeliveryMethod deliveryMethod;
  Object? uploadError;
  Object? transitionError;
  OrderPhotoKind? uploadedKind;
  OrderTransitionRequest? lastRequest;
  String? fabricPhotoKey;

  _TailorRepo(
    this.timeline, {
    this.measurements,
    this.deliveryMethod = DeliveryMethod.delivery,
  });

  @override
  Future<OrderDetail> getOrderDetail(String orderId) async => OrderDetail(
        orderId: orderId,
        tailorId: 'tailor-1',
        title: timeline.title,
        status: timeline.status,
        group: OrderGroup.inProgress,
        priceMinor: timeline.priceMinor,
        currency: timeline.currency,
        requiresMaterialPickup: true,
        deliveryMethod: deliveryMethod,
        placedAtUtc: DateTime.utc(2026, 12, 1),
        nextActions: timeline.nextActions,
        events: timeline.events,
        exceptions: timeline.exceptions,
        measurements: measurements,
      );

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async => OrderTracking(
        orderId: orderId,
        orderStatus: timeline.status.apiValue,
        trips: const [],
      );

  @override
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) async {
    if (uploadError case final error?) throw error;
    uploadedKind = kind;
    return 'orders/$orderId/${kind.name}/1.jpg';
  }

  @override
  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) async {
    fabricPhotoKey = photoKey;
    return timeline;
  }

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    lastRequest = request;
    if (transitionError case final error?) throw error;
    return timeline;
  }
}

class _CustomerRepo extends Fake implements CustomerOrdersRepository {
  final OrderTimeline timeline;
  OrderTransitionRequest? lastRequest;

  _CustomerRepo(this.timeline);

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) async =>
      CustomerOrderDetail(
        orderId: orderId,
        tailorId: 'tailor-1',
        title: timeline.title,
        status: timeline.status,
        group: OrderGroup.inProgress,
        priceMinor: timeline.priceMinor,
        currency: timeline.currency,
        requiresMaterialPickup: true,
        deliveryMethod: DeliveryMethod.delivery,
        completionDate: timeline.completionDate,
        placedAtUtc: DateTime.utc(2026, 12, 1),
        nextActions: timeline.nextActions,
        events: timeline.events,
        exceptions: timeline.exceptions,
      );

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async => OrderTracking(
        orderId: orderId,
        orderStatus: timeline.status.apiValue,
        trips: const [],
      );

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    lastRequest = request;
    return timeline;
  }
}

class _RiderRepo extends Fake implements RiderRepository {
  final RiderTrip trip;
  _RiderRepo(this.trip);

  @override
  Future<RiderTrip> getTrip(String tripId) async => trip;
}

class _MeasureRepo extends Fake implements MeasurementRepository {
  int created = 0;
  int versions = 0;

  MeasurementVersion _version(MeasurementValues values, int number) =>
      MeasurementVersion(
        versionId: 'v-$number',
        setId: 'set-1',
        number: number,
        source: MeasurementSource.manual,
        isEstimate: false,
        values: values,
        createdAtUtc: DateTime.utc(2026, 12, 24),
        unusual: [
          if ((values.wristCm ?? 0) > 35)
            UnusualMeasurement(
              field: 'wristCm',
              valueCm: values.wristCm!,
              usualMinCm: 10,
              usualMaxCm: 35,
            ),
        ],
      );

  @override
  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) async {
    created++;
    return MeasurementSet(
      setId: 'set-1',
      name: name ?? 'Mine',
      relationship: relationship,
      gender: gender,
      current: _version(values, 1),
      versions: const [],
      createdAtUtc: DateTime.utc(2026, 12, 24),
      updatedAtUtc: DateTime.utc(2026, 12, 24),
    );
  }

  @override
  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  }) async {
    versions++;
    return _version(values, 2);
  }
}

OrderTimeline _timeline(
  OrderStatus status, {
  List<OrderStatus> next = const [],
  OrderExceptions? exceptions,
  List<OrderPhoto> photos = const [],
  List<OrderEvent>? events,
  DateTime? completionDate,
}) =>
    OrderTimeline(
      orderId: 'ord-1',
      title: 'Royal Agbada',
      status: status,
      priceMinor: 4500000,
      currency: 'NGN',
      requiresMaterialPickup: true,
      completionDate: completionDate,
      nextActions: next,
      exceptions: exceptions,
      photos: photos,
      events: events ??
          [
            OrderEvent(
              sequence: 1,
              toStatus: status,
              actor: OrderActor.tailor,
              occurredAtUtc: DateTime.utc(2026, 12, 12),
            ),
          ],
    );

Future<void> _pump(
  WidgetTester tester,
  Widget home, {
  UserRole role = UserRole.tailor,
  List<Override> overrides = const [],
}) async {
  tester.view.physicalSize = const Size(1600, 12000);
  tester.view.devicePixelRatio = 2;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        realtimeNotificationServiceProvider.overrideWithValue(_NoRealtime()),
        authControllerProvider.overrideWith(() => _SignedIn(role)),
        notificationsControllerProvider.overrideWith((_) => _NoNotifications()),
        cameraPhotoPickerProvider.overrideWithValue(() async => _photo),
        ...overrides,
      ],
      child: MaterialApp(theme: AppTheme.light, home: home),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _pumpTailor(WidgetTester tester, _TailorRepo repo) => _pump(
      tester,
      const TailorOrderDetailPage(orderId: 'ord-1'),
      overrides: [tailorOrdersRepositoryProvider.overrideWithValue(repo)],
    );

Future<void> _pumpCustomer(WidgetTester tester, _CustomerRepo repo) => _pump(
      tester,
      const CustomerOrderDetailPage(orderId: 'ord-1'),
      role: UserRole.customer,
      overrides: [customerOrdersRepositoryProvider.overrideWithValue(repo)],
    );

Future<void> _tap(WidgetTester tester, String key) async {
  await tester.tap(find.byKey(Key(key)));
  await tester.pumpAndSettle();
}

RiderTrip _transferTrip() => RiderTrip(
      tripId: 'trip-1',
      orderId: 'ord-1',
      kind: TripKind.delivery,
      status: RiderTripStatus.assigned,
      fromArea: 'Yaba',
      toArea: 'Lekki',
      distanceMeters: 9000,
      riderPayMinor: 150000,
      currency: 'NGN',
      assignedAtUtc: DateTime.utc(2026, 12, 24),
      pickedUpAtUtc: DateTime.utc(2026, 12, 24),
      nextHandover: HandoverStage.transfer,
      nextHandoverNeedsPin: true,
    );

void main() {
  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  group('Ready needs a photo', () {
    testWidgets('the tailor must take one before the order moves',
        (tester) async {
      final repo = _TailorRepo(
        _timeline(OrderStatus.fittingQc, next: [OrderStatus.readyForPickup]),
      );
      await _pumpTailor(tester, repo);

      await _tap(tester, 'order_action_ReadyForPickup');
      final confirm = find.byKey(const Key('proof_photo_confirm_button'));
      expect(tester.widget<FilledButton>(confirm).onPressed, isNull);

      await _tap(tester, 'proof_photo_take_button');
      await _tap(tester, 'proof_photo_confirm_button');

      expect(repo.uploadedKind, OrderPhotoKind.ready);
      expect(repo.lastRequest?.photoKey, 'orders/ord-1/ready/1.jpg');
      expect(find.byKey(const Key('proof_photo_confirm_button')), findsNothing);
    });

    testWidgets('a refusal keeps the photo on screen with the reason',
        (tester) async {
      final repo = _TailorRepo(
        _timeline(OrderStatus.fittingQc, next: [OrderStatus.readyForPickup]),
      )..transitionError = const ValidationFailure('Take the photo again.');
      await _pumpTailor(tester, repo);

      await _tap(tester, 'order_action_ReadyForPickup');
      await _tap(tester, 'proof_photo_take_button');
      await _tap(tester, 'proof_photo_confirm_button');

      expect(find.text('Take the photo again.'), findsOneWidget);
      expect(find.byKey(const Key('proof_photo_preview')), findsOneWidget);
    });

    testWidgets('still works where photo storage is not set up',
        (tester) async {
      final repo = _TailorRepo(
        _timeline(OrderStatus.fittingQc, next: [OrderStatus.readyForPickup]),
      )..uploadError = const ServerFailure('Not configured', 503);
      await _pumpTailor(tester, repo);

      await _tap(tester, 'order_action_ReadyForPickup');
      await _tap(tester, 'proof_photo_take_button');
      await _tap(tester, 'proof_photo_confirm_button');

      expect(repo.lastRequest?.to, OrderStatus.readyForPickup);
      expect(repo.lastRequest?.photoKey, isNull);
    });

    test('uploads to the signed link without the sign-in token', () async {
      final calls = <RequestOptions>[];
      final dio = Dio(
        BaseOptions(
          baseUrl: 'https://api.test',
          headers: {'Authorization': 'Bearer secret'},
        ),
      )..httpClientAdapter = _Adapter((options) {
          calls.add(options);
          return {
            'photoKey': 'orders/ord-1/ready/1.jpg',
            'uploadUrl': 'https://storage.test/put',
          };
        });
      final uploads = Dio()
        ..httpClientAdapter = _Adapter((options) {
          calls.add(options);
          return const {};
        });

      final key = await TailorOrdersRemoteDatasource(dio, uploadDio: uploads)
          .uploadPhoto(
        orderId: 'ord-1',
        kind: OrderPhotoKind.ready,
        bytes: _photo.bytes,
        contentType: _photo.contentType,
      );

      expect(key, 'orders/ord-1/ready/1.jpg');
      expect(calls.first.data, {'kind': 'Ready', 'contentType': 'image/jpeg'});
      expect(calls.last.method, 'PUT');
      expect(calls.last.headers.containsKey('Authorization'), isFalse);
    });
  });

  group('Fabric going home', () {
    final waiting = FabricReturn(
      dueAtUtc: DateTime.utc(2026, 12, 26, 10),
      photoNeeded: true,
      payoutsPaused: true,
    );

    testWidgets('the tailor photographs it and sees that payouts are paused',
        (tester) async {
      final repo = _TailorRepo(
        _timeline(
          OrderStatus.cancelled,
          exceptions: OrderExceptions(
            cancelledForLateTailor: true,
            fabricReturn: waiting,
          ),
        ),
      );
      await _pumpTailor(tester, repo);

      expect(
        find.byKey(const Key('fabric_return_payouts_paused')),
        findsOneWidget,
      );
      await _tap(tester, 'fabric_return_photo_button');
      await _tap(tester, 'proof_photo_take_button');
      await _tap(tester, 'proof_photo_confirm_button');

      expect(repo.uploadedKind, OrderPhotoKind.fabricReturn);
      expect(repo.fabricPhotoKey, 'orders/ord-1/fabricReturn/1.jpg');
    });

    testWidgets('the customer sees when it is due and that it may be cut',
        (tester) async {
      await _pumpCustomer(
        tester,
        _CustomerRepo(
          _timeline(
            OrderStatus.cancelled,
            exceptions: OrderExceptions(fabricReturn: waiting),
          ),
        ),
      );

      expect(find.byKey(const Key('fabric_return_card')), findsOneWidget);
      expect(find.textContaining('may already be cut'), findsOneWidget);
      expect(find.byKey(const Key('fabric_return_photo_button')), findsNothing);
      expect(
        find.byKey(const Key('fabric_return_payouts_paused')),
        findsNothing,
      );
    });
  });

  group('Customer choices', () {
    testWidgets('a tailor who never set a date can be cancelled',
        (tester) async {
      await _pumpCustomer(
        tester,
        _CustomerRepo(
          _timeline(
            OrderStatus.materialReceived,
            next: [OrderStatus.cancelled],
            exceptions: OrderExceptions(
              lateSinceUtc: DateTime.utc(2026, 12, 20),
            ),
          ),
        ),
      );

      expect(
        find.text("Your tailor hasn't set a completion date."),
        findsOneWidget,
      );
      expect(find.textContaining('Keep waiting'), findsOneWidget);
      expect(
        find.byKey(const Key('cancel_late_order_button')),
        findsOneWidget,
      );
      expect(find.byKey(const Key('cancel_order_button')), findsNothing);
    });

    testWidgets("reports a garment that isn't finished", (tester) async {
      final repo = _CustomerRepo(
        _timeline(
          OrderStatus.readyForPickup,
          next: [OrderStatus.disputed],
          exceptions: const OrderExceptions(finishedLate: true),
        ),
      );
      await _pumpCustomer(tester, repo);

      await _tap(tester, 'report_unfinished_button');
      await tester.enterText(
        find.byKey(const Key('unfinished_reason_field')),
        'No sleeves',
      );
      await _tap(tester, 'confirm_unfinished_button');

      expect(repo.lastRequest?.to, OrderStatus.disputed);
      expect(repo.lastRequest?.reason, "This isn't finished: No sleeves");
    });

    testWidgets('no such button for an order that was on time',
        (tester) async {
      await _pumpCustomer(
        tester,
        _CustomerRepo(
          _timeline(
            OrderStatus.readyForPickup,
            next: [OrderStatus.disputed],
            exceptions: const OrderExceptions(),
          ),
        ),
      );

      expect(find.byKey(const Key('report_unfinished_button')), findsNothing);
      expect(find.byKey(const Key('report_problem_button')), findsOneWidget);
    });

    testWidgets("the timeline names the rider and the remake's due date shows",
        (tester) async {
      await _pumpCustomer(
        tester,
        _CustomerRepo(
          _timeline(
            OrderStatus.sewing,
            exceptions: OrderExceptions(remakeDueDate: DateTime(2026, 12, 31)),
            events: [
              OrderEvent(
                sequence: 1,
                toStatus: OrderStatus.materialReceived,
                actor: OrderActor.rider,
                actorName: 'Musa',
                occurredAtUtc: DateTime.utc(2026, 12, 12),
              ),
            ],
          ),
        ),
      );

      expect(find.text('By Rider · Musa'), findsOneWidget);
      expect(
        find.text('Your remake should be ready by 31 Dec 2026'),
        findsOneWidget,
      );
    });
  });

  testWidgets('the tailor sees which measurements to check, and "Collected"',
      (tester) async {
    await _pumpTailor(
      tester,
      _TailorRepo(
        _timeline(OrderStatus.delivered),
        deliveryMethod: DeliveryMethod.selfPickup,
        measurements: const OrderMeasurements(
          versionId: 'v-1',
          setId: 'set-1',
          number: 1,
          isEstimate: false,
          values: MeasurementValues(wristCm: 60),
          unusual: [
            UnusualMeasurement(
              field: 'wristCm',
              valueCm: 60,
              usualMinCm: 10,
              usualMaxCm: 35,
            ),
          ],
        ),
      ),
    );

    expect(find.text('This measurement looks unusual'), findsOneWidget);
    expect(find.textContaining('Wrist: 60'), findsOneWidget);
    expect(find.text('Collected'), findsOneWidget);
  });

  testWidgets('unusual measurements are saved, then can be corrected',
      (tester) async {
    final repo = _MeasureRepo();
    await _pump(
      tester,
      const ManualMeasurementPage(),
      role: UserRole.customer,
      overrides: [measurementRepositoryProvider.overrideWithValue(repo)],
    );

    await tester.tap(find.text('Female'));
    await tester.pumpAndSettle();

    final wrist = find.byKey(const Key('measure_field_wristCm'));
    await tester.enterText(wrist, '60');
    await _tap(tester, 'save_manual_measurements_button');
    expect(find.textContaining('Wrist: 60'), findsOneWidget);

    await _tap(tester, 'unusual_measurements_fix_button');
    await tester.enterText(wrist, '16');
    await _tap(tester, 'save_manual_measurements_button');

    expect(repo.created, 1, reason: 'the correction updates the same set');
    expect(repo.versions, 1);
    expect(find.byKey(const Key('unusual_measurements_notice')), findsNothing);
  });

  group('Goods moving to another rider', () {
    test('the new rider does not carry them until they take over', () {
      final trip = _transferTrip();
      expect(trip.isCarryingGoods, isFalse);
      expect(trip.isAtCustomerStop, isFalse);
      expect(
        buildRiderTripSteps(trip)
            .indexWhere((s) => s.state == RiderTripStepState.current),
        1,
      );
    });

    testWidgets('the new rider is asked for the other rider\'s code',
        (tester) async {
      await _pump(
        tester,
        const RiderHandoverPage(
          tripId: 'trip-1',
          stage: HandoverStage.transfer,
        ),
        role: UserRole.rider,
        overrides: [
          riderRepositoryProvider.overrideWithValue(_RiderRepo(_transferTrip())),
        ],
      );

      expect(find.text('Take over the goods'), findsOneWidget);
      expect(
        find.textContaining('Ask the other rider for their 4-digit code'),
        findsOneWidget,
      );
      expect(find.text('I have the goods'), findsOneWidget);
    });

    testWidgets('the first rider sees who to hand them to, with the code',
        (tester) async {
      await _pump(
        tester,
        const Scaffold(
          body: GoodsToPassOnCard(
            goods: GoodsToPassOn(
              tripId: 'trip-1',
              orderId: 'ord-1',
              kind: TripKind.delivery,
              code: '4821',
              nextRiderName: 'Bola',
              nextRiderPhone: '+2348030000000',
            ),
          ),
        ),
        role: UserRole.rider,
      );

      expect(find.text('Hand these goods to Bola'), findsOneWidget);
      expect(find.text('Your code: 4821'), findsOneWidget);
      expect(find.text('Call Bola'), findsOneWidget);
    });
  });

  test('reads the new timeline fields', () {
    final timeline = TailorOrderModels.parseTimeline({
      'orderId': 'ord-1',
      'title': 'Agbada',
      'status': 'Cancelled',
      'priceMinor': 100,
      'currency': 'NGN',
      'requiresMaterialPickup': true,
      'nextActions': <String>[],
      'events': [
        {
          'sequence': 1,
          'toStatus': 'MaterialReceived',
          'actor': 'Rider',
          'actorName': 'Musa',
          'occurredAtUtc': '2026-12-12T10:00:00Z',
        },
      ],
      'exceptions': {
        'canRequestExtension': false,
        'remakesUsed': 1,
        'remakesLeft': 1,
        'cancelledForLateTailor': true,
        'remakeDueDate': '2026-12-31',
        'finishedLate': true,
        'fabricReturn': {
          'dueAtUtc': '2026-12-26T10:00:00Z',
          'photoNeeded': true,
          'payoutsPaused': true,
        },
      },
      'photos': [
        {
          'kind': 'Ready',
          'takenAtUtc': '2026-12-20T10:00:00Z',
          'url': 'https://storage.test/ready.jpg',
        },
      ],
    });

    expect(timeline.events.single.actorName, 'Musa');
    expect(timeline.exceptions?.remakeDueDate, DateTime(2026, 12, 31));
    expect(timeline.exceptions?.finishedLate, isTrue);
    expect(timeline.exceptions?.fabricReturn?.payoutsPaused, isTrue);
    expect(timeline.photos.single.kind, OrderPhotoKind.ready);
  });
}

class _Adapter implements HttpClientAdapter {
  final Object Function(RequestOptions options) respond;
  _Adapter(this.respond);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async =>
      ResponseBody.fromString(
        jsonEncode(respond(options)),
        200,
        headers: {
          Headers.contentTypeHeader: [Headers.jsonContentType],
        },
      );

  @override
  void close({bool force = false}) {}
}
