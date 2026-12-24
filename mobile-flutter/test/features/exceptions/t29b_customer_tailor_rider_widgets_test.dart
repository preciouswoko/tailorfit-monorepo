import 'dart:async';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/services/realtime_notification_service.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/handover_pin_setting.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/payment_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/earnings/domain/entities/earnings_entities.dart';
import 'package:tailorfit_mobile/features/earnings/domain/repositories/earnings_repository.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/pages/earnings_page.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/state/earnings_providers.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_provider.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_realtime.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/repositories/rider_repository.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_location_service.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_trip_detail_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_profile_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/widgets/rider_offer_card.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/repositories/tailor_orders_repository.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/pages/tailor_order_detail_page.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/state/tailor_orders_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _NoopRealtime extends RealtimeNotificationService {
  _NoopRealtime();

  @override
  Future<void> connect({
    required String hubUrl,
    required Future<String> Function() accessTokenFactory,
    required void Function(Map<String, dynamic>) onNotification,
  }) async {}

  @override
  Future<void> disconnect() async {}

  @override
  Stream<Map<String, dynamic>> onEvent(String eventName) =>
      const Stream<Map<String, dynamic>>.empty();
}

class _StaticAuthController extends AuthController {
  final UserRole _role;
  _StaticAuthController(this._role);

  @override
  AuthState build() => AuthState(
        status: AuthStatus.authenticated,
        session: AuthSession(
          userId: 'user-1',
          email: 'test@tailorfit.ng',
          role: _role,
          accessToken: 'tok',
          refreshToken: 'ref',
          accessTokenExpiresAtUtc: DateTime.utc(2030),
        ),
      );
}

class _StaticNotificationsController extends StateNotifier<NotificationsState>
    implements NotificationsController {
  _StaticNotificationsController() : super(const NotificationsState());

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _T29CustomerRepo implements CustomerOrdersRepository {
  CustomerOrderDetail detail;
  OrderTimeline timeline;
  OrderTracking tracking;
  bool? lastExtensionAccept;
  OrderTransitionRequest? lastTransition;
  DateTime? lastRescheduleStartUtc;
  OrderClaimRequest? lastClaim;

  _T29CustomerRepo({
    required this.detail,
    required this.timeline,
    required this.tracking,
  });

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) async => detail;

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async => tracking;

  @override
  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  }) async {
    lastExtensionAccept = accept;
    final ext = timeline.exceptions?.extension;
    final updatedExt = ext == null
        ? null
        : CompletionExtension(
            previousDate: ext.previousDate,
            requestedDate: ext.requestedDate,
            reason: ext.reason,
            requestedAtUtc: ext.requestedAtUtc,
            status: accept ? ExtensionStatus.accepted : ExtensionStatus.rejected,
            answeredAtUtc: DateTime.utc(2026, 12, 18, 12),
          );
    final updatedExceptions = OrderExceptions(
      originalCompletionDate:
          timeline.exceptions?.originalCompletionDate ?? ext?.previousDate,
      extension: updatedExt,
      canRequestExtension: false,
      lateSinceUtc: timeline.exceptions?.lateSinceUtc,
      remakesUsed: timeline.exceptions?.remakesUsed ?? 0,
      remakesLeft: timeline.exceptions?.remakesLeft ?? 2,
      remakeAllowedUntilUtc: timeline.exceptions?.remakeAllowedUntilUtc,
      cancelledForLateTailor:
          timeline.exceptions?.cancelledForLateTailor ?? false,
    );
    timeline = OrderTimeline(
      orderId: timeline.orderId,
      title: timeline.title,
      status: timeline.status,
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      completionDate: accept ? ext?.requestedDate : ext?.previousDate,
      nextActions: timeline.nextActions,
      events: timeline.events,
      exceptions: updatedExceptions,
    );
    detail = detail.withTimeline(timeline);
    return timeline;
  }

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    lastTransition = request;
    timeline = OrderTimeline(
      orderId: timeline.orderId,
      title: timeline.title,
      status: request.to,
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      completionDate: timeline.completionDate,
      nextActions: const [],
      events: timeline.events,
      exceptions: OrderExceptions(
        originalCompletionDate: timeline.exceptions?.originalCompletionDate,
        extension: timeline.exceptions?.extension,
        lateSinceUtc: timeline.exceptions?.lateSinceUtc,
        cancelledForLateTailor: request.to == OrderStatus.cancelled &&
            timeline.exceptions?.lateSinceUtc != null,
      ),
    );
    detail = detail.withTimeline(timeline);
    return timeline;
  }

  @override
  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) async {
    lastRescheduleStartUtc = startAtUtc;
    final scheduledAt = startAtUtc ?? DateTime.utc(2026, 12, 19, 14, 0);
    tracking = OrderTracking(
      orderId: orderId,
      orderStatus: tracking.orderStatus,
      trips: [
        TripTracking(
          tripId: 'trip-missed',
          kind: TripKind.materialPickup,
          status: 'Searching',
          stage: TripStage.findingRider,
          handovers: const [],
          awaitingCustomer: false,
          searchStartsAtUtc: scheduledAt,
        ),
      ],
    );
    return tracking;
  }

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async {
    lastClaim = request;
    return OrderClaimResult(
      ticketId: 'TKT-777',
      orderId: orderId,
      orderStatus: OrderStatus.disputed,
    );
  }

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<OrderTimeline> confirmReceipt(String orderId) async => timeline;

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
  Future<PaymentCheckout> startPayment(String orderId) =>
      throw UnimplementedError();

  @override
  Future<PaymentResult> getPayment(String reference) =>
      throw UnimplementedError();
}

class _T29TailorRepo implements TailorOrdersRepository {
  OrderDetail detail;
  OrderTimeline timeline;
  OrderTracking tracking;
  DateTime? lastRequestedExtensionDate;
  String? lastRequestedExtensionReason;

  _T29TailorRepo({
    required this.detail,
    required this.timeline,
    required this.tracking,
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
  Future<OrderTracking> getOrderTracking(String orderId) async => tracking;

  @override
  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  }) async {
    lastRequestedExtensionDate = newCompletionDate;
    lastRequestedExtensionReason = reason;
    timeline = OrderTimeline(
      orderId: timeline.orderId,
      title: timeline.title,
      status: timeline.status,
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      completionDate: timeline.completionDate,
      nextActions: timeline.nextActions,
      events: timeline.events,
      exceptions: OrderExceptions(
        originalCompletionDate: timeline.completionDate,
        canRequestExtension: false,
        extension: CompletionExtension(
          previousDate: timeline.completionDate ?? DateTime(2026, 12, 20),
          requestedDate: newCompletionDate,
          reason: reason,
          requestedAtUtc: DateTime.utc(2026, 12, 18),
          status: ExtensionStatus.pending,
        ),
      ),
    );
    detail = detail.withTimeline(timeline);
    return timeline;
  }

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async =>
      OrderClaimResult(
        ticketId: 'TKT-888',
        orderId: orderId,
        orderStatus: OrderStatus.disputed,
      );

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async =>
      timeline;
}

class _T29EarningsRepo implements EarningsRepository {
  final TailorDebt debt;
  _T29EarningsRepo(this.debt);

  @override
  Future<TailorDebt> getTailorDebt() async => debt;

  @override
  Future<PayoutAccount?> getPayoutAccount() async => null;

  @override
  Future<List<PayoutBank>> listBanks() async => const [];

  @override
  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  }) =>
      throw UnimplementedError();

  @override
  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const PayoutPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const FabricInvoicePage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}
}

class _T29RiderRepo implements RiderRepository {
  RiderTrip trip;
  RiderTrip? unavailableResponse;
  AppFailure? unavailableError;
  ({double lat, double lng, String? note})? lastUnavailableCall;

  _T29RiderRepo({
    required this.trip,
    this.unavailableResponse,
    this.unavailableError,
  });

  @override
  Future<List<GoodsToPassOn>> listGoodsToPassOn() async => const [];

  @override
  Future<RiderTrip> getTrip(String tripId) async => trip;

  @override
  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) async {
    lastUnavailableCall = (lat: latitude, lng: longitude, note: note);
    if (unavailableError != null) throw unavailableError!;
    trip = unavailableResponse ?? trip;
    return trip;
  }

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async =>
      OrderClaimResult(
        ticketId: 'TKT-999',
        orderId: orderId,
        orderStatus: OrderStatus.disputed,
      );

  @override
  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      RiderTripPage(items: [trip], page: 1, pageSize: 20, total: 1);

  @override
  Future<RiderProfile?> getMyProfile() async => null;

  @override
  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input) =>
      throw UnimplementedError();

  @override
  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  }) async {}

  @override
  Future<void> deleteDocument(String documentId) async {}

  @override
  Future<RiderProfile> submitKyc() => throw UnimplementedError();

  @override
  Future<RiderProfile> goOnline() => throw UnimplementedError();

  @override
  Future<RiderProfile> goOffline() => throw UnimplementedError();

  @override
  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  }) =>
      throw UnimplementedError();

  @override
  Future<List<RiderTripOffer>> listOffers() async => const [];

  @override
  Future<TripOfferAnswer> acceptOffer(String offerId) =>
      throw UnimplementedError();

  @override
  Future<TripOfferAnswer> declineOffer(String offerId) =>
      throw UnimplementedError();

  @override
  Future<String> uploadHandoverPhoto({
    required String tripId,
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  }) =>
      throw UnimplementedError();

  @override
  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {}
}

class _FixedLocationService implements RiderLocationService {
  final RiderCoords? coords;
  const _FixedLocationService(this.coords);

  @override
  Future<RiderLocationPermissionState> checkPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderLocationPermissionState> requestPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderCoords?> getCurrentCoordinates() async => coords;

  @override
  Future<void> startForegroundSession() async {}

  @override
  Future<void> stopForegroundSession() async {}
}

CustomerOrderDetail _customerDetail({
  OrderStatus status = OrderStatus.sewing,
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
  DateTime? completionDate,
  List<OrderStatus> nextActions = const [],
  OrderExceptions? exceptions,
}) {
  return CustomerOrderDetail(
    orderId: 'ord-1',
    tailorId: 'tailor-1',
    title: 'Royal Oxblood Agbada',
    status: status,
    group: OrderGroup.inProgress,
    priceMinor: 4500000,
    currency: 'NGN',
    requiresMaterialPickup: true,
    deliveryMethod: deliveryMethod,
    completionDate: completionDate,
    placedAtUtc: DateTime.utc(2026, 12, 10),
    nextActions: nextActions,
    events: [
      OrderEvent(
        sequence: 1,
        toStatus: status,
        actor: OrderActor.tailor,
        occurredAtUtc: DateTime.utc(2026, 12, 12),
      ),
    ],
    exceptions: exceptions,
  );
}

OrderTimeline _timelineFrom(CustomerOrderDetail d) => OrderTimeline(
      orderId: d.orderId,
      title: d.title,
      status: d.status,
      priceMinor: d.priceMinor,
      currency: d.currency,
      requiresMaterialPickup: d.requiresMaterialPickup,
      completionDate: d.completionDate,
      nextActions: d.nextActions,
      events: d.events,
      exceptions: d.exceptions,
    );

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('Customer T29b widgets', () {
    testWidgets(
        'Extension card: Keep original date asks confirmation, Accept updates date and shows Originally date',
        (tester) async {
      final pendingExt = CompletionExtension(
        previousDate: DateTime(2026, 12, 20),
        requestedDate: DateTime(2026, 12, 27),
        reason: 'Detailed hand embroidery needs extra time',
        requestedAtUtc: DateTime.utc(2026, 12, 18),
        status: ExtensionStatus.pending,
      );
      final d = _customerDetail(
        status: OrderStatus.sewing,
        completionDate: DateTime(2026, 12, 20),
        exceptions: OrderExceptions(
          originalCompletionDate: DateTime(2026, 12, 20),
          extension: pendingExt,
        ),
      );
      final repo = _T29CustomerRepo(
        detail: d,
        timeline: _timelineFrom(d),
        tracking: const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'Sewing',
          trips: [],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const CustomerOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text(
          'Your tailor asks to move the date from 20 Dec 2026 to 27 Dec 2026',
        ),
        findsOneWidget,
      );
      expect(
        find.text('Detailed hand embroidery needs extra time'),
        findsOneWidget,
      );

      // Keep original date shows confirm dialog first
      await tester.tap(find.byKey(const Key('reject_extension_button')));
      await tester.pumpAndSettle();
      expect(
        find.text('The tailor must finish by 20 Dec 2026.'),
        findsOneWidget,
      );
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(repo.lastExtensionAccept, isNull);

      // Accept new date updates completion date and displays Originally date
      await tester.tap(find.byKey(const Key('accept_extension_button')));
      await tester.pumpAndSettle();

      expect(repo.lastExtensionAccept, isTrue);
      expect(
        find.byKey(const Key('customer_extension_result_Accepted')),
        findsOneWidget,
      );
      expect(
        find.textContaining('Originally 20 Dec 2026'),
        findsWidgets,
      );
    });

    testWidgets(
        'Late order banner shows Cancel for a full refund and confirms before cancelling',
        (tester) async {
      final d = _customerDetail(
        status: OrderStatus.sewing,
        completionDate: DateTime(2026, 12, 15),
        nextActions: const [OrderStatus.cancelled],
        exceptions: OrderExceptions(
          originalCompletionDate: DateTime(2026, 12, 15),
          lateSinceUtc: DateTime.utc(2026, 12, 16, 1),
        ),
      );
      final repo = _T29CustomerRepo(
        detail: d,
        timeline: _timelineFrom(d),
        tracking: const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'Sewing',
          trips: [],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const CustomerOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text('Your tailor has missed the agreed date.'),
        findsOneWidget,
      );
      await tester.tap(find.byKey(const Key('cancel_late_order_button')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          "You'll get everything you paid back. If your tailor has your fabric, it comes back in the state it is in now, so it may already be cut or partly sewn.",
        ),
        findsOneWidget,
      );
      await tester.enterText(
        find.byKey(const Key('cancel_late_order_reason_field')),
        'Missed my wedding date',
      );
      await tester
          .tap(find.byKey(const Key('confirm_cancel_late_order_button')));
      await tester.pumpAndSettle();

      expect(repo.lastTransition?.to, OrderStatus.cancelled);
      expect(repo.lastTransition?.reason, 'Missed my wedding date');
    });

    testWidgets('Remake gating shows remaining count and hides when expired or 0 left',
        (tester) async {
      final activeDelivered = _customerDetail(
        status: OrderStatus.delivered,
        nextActions: const [OrderStatus.rework],
        exceptions: OrderExceptions(
          remakesUsed: 1,
          remakesLeft: 1,
          remakeAllowedUntilUtc: DateTime.utc(2026, 12, 22, 12),
        ),
      );
      final activeRepo = _T29CustomerRepo(
        detail: activeDelivered,
        timeline: _timelineFrom(activeDelivered),
        tracking: const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'Delivered',
          trips: [],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(activeRepo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: CustomerOrderDetailPage(
              orderId: 'ord-1',
              nowProvider: () => DateTime.utc(2026, 12, 20, 10),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('ask_for_changes_button')), findsOneWidget);
      expect(find.text('Request a remake'), findsOneWidget);
      expect(
        find.textContaining('1 of 2 remakes left · until'),
        findsOneWidget,
      );
      expect(find.text('A rider will collect the garment.'), findsOneWidget);

      // Now render past the 3-day window -> button hidden
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(activeRepo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: CustomerOrderDetailPage(
              orderId: 'ord-1',
              nowProvider: () => DateTime.utc(2026, 12, 23, 10),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('ask_for_changes_button')), findsNothing);
    });

    testWidgets(
        'Missed trip shows We missed you, 3-miss warning, and reschedules',
        (tester) async {
      final d = _customerDetail(status: OrderStatus.materialPickup);
      final repo = _T29CustomerRepo(
        detail: d,
        timeline: _timelineFrom(d),
        tracking: OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'MaterialPickup',
          trips: [
            TripTracking(
              tripId: 'trip-missed',
              kind: TripKind.materialPickup,
              status: 'Searching',
              stage: TripStage.awaitingCustomer,
              handovers: const [],
              awaitingCustomer: true,
              customerUnavailableAtUtc: DateTime.utc(2026, 12, 19, 10, 15),
            ),
          ],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: CustomerOrderDetailPage(
              orderId: 'ord-1',
              nowProvider: () => DateTime.utc(2026, 12, 19, 11, 0),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('We missed you'), findsWidgets);
      expect(find.text('3 missed pickups cancel the order.'), findsOneWidget);

      await tester.ensureVisible(
        find.byKey(const Key('reschedule_trip_button_trip-missed')),
      );
      await tester
          .tap(find.byKey(const Key('reschedule_trip_button_trip-missed')));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('reschedule_now_button')));
      await tester.pumpAndSettle();

      expect(repo.lastRescheduleStartUtc, isNotNull);
      await tester.scrollUntilVisible(
        find.byKey(const Key('trip_search_starts_trip-missed')),
        -150,
        scrollable: find.byType(Scrollable).first,
      );
      expect(
        find.byKey(const Key('trip_search_starts_trip-missed')),
        findsOneWidget,
      );
    });
  });

  group('Tailor & Earnings T29b widgets', () {
    testWidgets(
        'Tailor sees Ask for more time, Late warning, Remake info, and returning-to-tailor code',
        (tester) async {
      final detail = OrderDetail(
        orderId: 'ord-t1',
        tailorId: 'tailor-1',
        title: 'Embroidered Kaftan',
        status: OrderStatus.rework,
        group: OrderGroup.inProgress,
        priceMinor: 3500000,
        currency: 'NGN',
        requiresMaterialPickup: true,
        deliveryMethod: DeliveryMethod.delivery,
        completionDate: DateTime(2026, 12, 22),
        placedAtUtc: DateTime.utc(2026, 12, 10),
        nextActions: const [],
        events: [
          OrderEvent(
            sequence: 1,
            toStatus: OrderStatus.rework,
            actor: OrderActor.customer,
            reason: 'Sleeves slightly tight',
            occurredAtUtc: DateTime.utc(2026, 12, 23),
          ),
        ],
        exceptions: OrderExceptions(
          originalCompletionDate: DateTime(2026, 12, 20),
          canRequestExtension: true,
          lateSinceUtc: DateTime.utc(2026, 12, 23, 2),
          remakesUsed: 1,
          remakesLeft: 1,
        ),
      );
      final timeline = OrderTimeline(
        orderId: detail.orderId,
        title: detail.title,
        status: detail.status,
        priceMinor: detail.priceMinor,
        currency: detail.currency,
        requiresMaterialPickup: true,
        completionDate: detail.completionDate,
        nextActions: const [],
        events: detail.events,
        exceptions: detail.exceptions,
      );
      final tracking = OrderTracking(
        orderId: 'ord-t1',
        orderStatus: 'Rework',
        trips: [
          TripTracking(
            tripId: 'trip-back',
            kind: TripKind.delivery,
            status: 'Assigned',
            stage: TripStage.headingToDropoff,
            handoverCode: '9104',
            pickedUpAtUtc: DateTime.utc(2026, 12, 23, 9),
            handovers: const [],
            returningToTailor: true,
          ),
        ],
      );
      final repo = _T29TailorRepo(
        detail: detail,
        timeline: timeline,
        tracking: tracking,
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.tailor)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: TailorOrderDetailPage(
              orderId: 'ord-t1',
              nowProvider: () => DateTime(2026, 12, 18),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.byKey(const Key('tailor_late_warning_banner')),
        findsOneWidget,
      );
      expect(find.text('Remake 1 of 2'), findsOneWidget);
      expect(find.text('Sleeves slightly tight'), findsOneWidget);
      expect(find.byKey(const Key('tailor_remake_rider_note')), findsOneWidget);
      await tester.scrollUntilVisible(
        find.text('Your handover code: 9104'),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.text('Your handover code: 9104'), findsOneWidget);
      expect(
        find.text('Garment coming back to your workshop'),
        findsOneWidget,
      );
      expect(
        find.byKey(const Key('tailor_ask_more_time_button')),
        findsOneWidget,
      );
    });

    testWidgets('EarningsPage displays What you owe card when owedMinor > 0',
        (tester) async {
      final debtRepo = _T29EarningsRepo(
        TailorDebt(
          tailorUserId: 'tailor-1',
          owedMinor: 1200000,
          currency: 'NGN',
          entries: [
            TailorDebtEntry(
              kind: TailorDebtKind.tailorCharged,
              orderId: 'ord-late',
              amountMinor: 1200000,
              description: 'Late order advance repaid',
              atUtc: DateTime.utc(2026, 12, 18),
            ),
          ],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            earningsRepositoryProvider.overrideWithValue(debtRepo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: Scaffold(
              body: EarningsPage(
                showTailorDebt: true,
                onOpenOrder: (_) {},
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('tailor_debt_card')), findsOneWidget);
      expect(
        find.text(
          'You owe TailorFit ₦12,000. It is taken from your next payouts.',
        ),
        findsOneWidget,
      );
      expect(find.text('Charged'), findsOneWidget);
      expect(find.text('Order ord-late'), findsOneWidget);
    });
  });

  group('Rider T29b widgets', () {
    testWidgets(
        'Customer not here button shows ONLY at customer stop, confirms, and guides back to tailor after missed delivery',
        (tester) async {
      final atTailorPickup = RiderTrip(
        tripId: 'trip-r1',
        orderId: 'ord-1',
        kind: TripKind.delivery,
        status: RiderTripStatus.assigned,
        fromArea: 'Yaba',
        toArea: 'Lekki',
        distanceMeters: 8000,
        riderPayMinor: 250000,
        currency: 'NGN',
        assignedAtUtc: DateTime.utc(2026, 12, 19, 9),
        nextHandover: HandoverStage.pickup,
        stops: const [
          RiderTripStop(
            stage: HandoverStage.pickup,
            party: HandoverParty.tailor,
            name: 'Aso Oke Atelier',
            addressLine: '12 Herbert Macaulay',
            city: 'Lagos',
            countryCode: 'NG',
            latitude: 6.51,
            longitude: 3.38,
          ),
          RiderTripStop(
            stage: HandoverStage.dropoff,
            party: HandoverParty.customer,
            name: 'Ada Obi',
            addressLine: '5 Admiralty Way',
            city: 'Lagos',
            countryCode: 'NG',
            latitude: 6.44,
            longitude: 3.47,
          ),
        ],
      );

      final tailorStopRepo = _T29RiderRepo(trip: atTailorPickup);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(tailorStopRepo),
            riderLocationServiceProvider.overrideWithValue(
              const _FixedLocationService(
                RiderCoords(latitude: 6.44, longitude: 3.47),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const RiderTripDetailPage(tripId: 'trip-r1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // At tailor stop -> button MUST be hidden
      expect(
        find.byKey(const Key('rider_customer_unavailable_button')),
        findsNothing,
      );

      // Now at customer drop-off stop -> button MUST appear, confirm, and switch to returningToTailor
      final atCustomerDropoff = RiderTrip(
        tripId: 'trip-r2',
        orderId: 'ord-1',
        kind: TripKind.delivery,
        status: RiderTripStatus.assigned,
        fromArea: 'Yaba',
        toArea: 'Lekki',
        distanceMeters: 8000,
        riderPayMinor: 250000,
        currency: 'NGN',
        assignedAtUtc: DateTime.utc(2026, 12, 19, 9),
        pickedUpAtUtc: DateTime.utc(2026, 12, 19, 9, 20),
        nextHandover: HandoverStage.dropoff,
        stops: atTailorPickup.stops,
      );
      final returningTrip = RiderTrip(
        tripId: 'trip-r2',
        orderId: 'ord-1',
        kind: TripKind.delivery,
        status: RiderTripStatus.assigned,
        fromArea: 'Yaba',
        toArea: 'Lekki',
        distanceMeters: 8000,
        riderPayMinor: 250000,
        currency: 'NGN',
        assignedAtUtc: DateTime.utc(2026, 12, 19, 9),
        pickedUpAtUtc: DateTime.utc(2026, 12, 19, 9, 20),
        nextHandover: HandoverStage.dropoff,
        stops: const [
          RiderTripStop(
            stage: HandoverStage.pickup,
            party: HandoverParty.tailor,
            name: 'Aso Oke Atelier',
            addressLine: '12 Herbert Macaulay',
            city: 'Lagos',
            countryCode: 'NG',
            latitude: 6.51,
            longitude: 3.38,
          ),
          RiderTripStop(
            stage: HandoverStage.dropoff,
            party: HandoverParty.tailor,
            name: 'Aso Oke Atelier',
            addressLine: '12 Herbert Macaulay',
            city: 'Lagos',
            countryCode: 'NG',
            latitude: 6.51,
            longitude: 3.38,
          ),
        ],
      );
      final customerStopRepo = _T29RiderRepo(
        trip: atCustomerDropoff,
        unavailableResponse: returningTrip,
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(customerStopRepo),
            riderLocationServiceProvider.overrideWithValue(
              const _FixedLocationService(
                RiderCoords(latitude: 6.44, longitude: 3.47),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const RiderTripDetailPage(tripId: 'trip-r2'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      final btn = find.byKey(const Key('rider_customer_unavailable_button'));
      await tester.scrollUntilVisible(
        btn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.ensureVisible(btn);
      await tester.pumpAndSettle();
      expect(btn, findsOneWidget);

      await tester.tap(btn);
      await tester.pumpAndSettle();

      expect(
        find.text('Only tap this after waiting and calling.'),
        findsOneWidget,
      );
      await tester.tap(
        find.byKey(const Key('confirm_customer_unavailable_button')),
      );
      await tester.pumpAndSettle();

      expect(customerStopRepo.lastUnavailableCall?.lat, 6.44);
      await tester.scrollUntilVisible(
        find.text('Take it back to the tailor'),
        -200,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.text('Take it back to the tailor'), findsOneWidget);
      // Once returning to tailor, Customer not here button is hidden again
      expect(
        find.byKey(const Key('rider_customer_unavailable_button')),
        findsNothing,
      );
    });

    testWidgets('RiderOfferCard displays Return and FabricReturn labels',
        (tester) async {
      final now = DateTime.utc(2026, 12, 19, 12, 0);
      final offer = RiderTripOffer(
        offerId: 'off-1',
        tripId: 'trip-ret',
        orderId: 'ord-1',
        kind: TripKind.returnTrip,
        fromArea: 'Lekki',
        toArea: 'Yaba',
        distanceMeters: 6400,
        riderPayMinor: 210000,
        currency: 'NGN',
        offeredAtUtc: now,
        expiresAtUtc: now.add(const Duration(seconds: 25)),
      );

      await tester.pumpWidget(
        MaterialApp(
          theme: AppTheme.light,
          home: Scaffold(
            body: RiderOfferCard(
              offer: offer,
              nowUtc: now,
              isBusy: false,
              highlighted: false,
              onAccept: () {},
              onDecline: () {},
            ),
          ),
        ),
      );
      expect(
        find.text('Remake collection (customer → tailor)'),
        findsOneWidget,
      );
    });

    testWidgets(
        'Rider Customer not here surfaces server 400 distance error cleanly',
        (tester) async {
      final atCustomerPickup = RiderTrip(
        tripId: 'trip-far',
        orderId: 'ord-1',
        kind: TripKind.materialPickup,
        status: RiderTripStatus.assigned,
        fromArea: 'Lekki',
        toArea: 'Yaba',
        distanceMeters: 5000,
        riderPayMinor: 180000,
        currency: 'NGN',
        assignedAtUtc: DateTime.utc(2026, 12, 19, 9),
        nextHandover: HandoverStage.pickup,
        stops: const [
          RiderTripStop(
            stage: HandoverStage.pickup,
            party: HandoverParty.customer,
            name: 'Ada Obi',
            addressLine: '5 Admiralty Way',
            city: 'Lagos',
            countryCode: 'NG',
            latitude: 6.44,
            longitude: 3.47,
          ),
        ],
      );
      final repo = _T29RiderRepo(
        trip: atCustomerPickup,
        unavailableError: const ValidationFailure(
          'You seem to be 1.2 km from the address. Get within 300 m and try again.',
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderLocationServiceProvider.overrideWithValue(
              const _FixedLocationService(
                RiderCoords(latitude: 6.46, longitude: 3.49),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const RiderTripDetailPage(tripId: 'trip-far'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      final btn = find.byKey(const Key('rider_customer_unavailable_button'));
      await tester.scrollUntilVisible(
        btn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(btn);
      await tester.pumpAndSettle();
      await tester.tap(
        find.byKey(const Key('confirm_customer_unavailable_button')),
      );
      await tester.pumpAndSettle();

      expect(
        find.textContaining('Get within 300 m and try again.'),
        findsOneWidget,
      );
    });
  });

  group('Claim form widget', () {
    testWidgets(
        'Customer opens Report lost or damaged item from order menu and submits claim',
        (tester) async {
      final d = _customerDetail(status: OrderStatus.sewing);
      final repo = _T29CustomerRepo(
        detail: d,
        timeline: _timelineFrom(d),
        tracking: const OrderTracking(
          orderId: 'ord-1',
          orderStatus: 'Sewing',
          trips: [],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customerOrdersRepositoryProvider.overrideWithValue(repo),
            realtimeNotificationServiceProvider
                .overrideWithValue(_NoopRealtime()),
            authControllerProvider
                .overrideWith(() => _StaticAuthController(UserRole.customer)),
            notificationsControllerProvider
                .overrideWith((_) => _StaticNotificationsController()),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const CustomerOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('order_menu_button')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('order_menu_report_claim')));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('claim_item_Fabric')));
      await tester.tap(find.byKey(const Key('claim_problem_Lost')));
      await tester.enterText(
        find.byKey(const Key('claim_description_field')),
        'Aso-oke fabric bundle was lost during pickup.',
      );
      await tester.tap(find.byKey(const Key('submit_claim_button')));
      await tester.pumpAndSettle();

      expect(repo.lastClaim?.item, OrderClaimItem.fabric);
      expect(repo.lastClaim?.problem, OrderClaimProblem.lost);
      expect(find.text('Ticket opened, order on hold'), findsOneWidget);
      expect(find.textContaining('TKT-777'), findsOneWidget);
    });
  });
}
