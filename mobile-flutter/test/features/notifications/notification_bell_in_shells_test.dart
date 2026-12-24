import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';
import 'package:tailorfit_mobile/features/customer/presentation/pages/customer_shell_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/handover_pin_setting.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/payment_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/earnings/domain/entities/earnings_entities.dart';
import 'package:tailorfit_mobile/features/earnings/domain/repositories/earnings_repository.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/state/earnings_providers.dart';
import 'package:tailorfit_mobile/features/legal/domain/entities/legal_document.dart';
import 'package:tailorfit_mobile/features/legal/presentation/state/legal_provider.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/widgets/notification_bell_button.dart';
import 'package:tailorfit_mobile/features/popups/domain/entities/app_popup.dart';
import 'package:tailorfit_mobile/features/popups/presentation/state/popup_providers.dart';
import 'package:tailorfit_mobile/features/premium/domain/entities/premium_entities.dart';
import 'package:tailorfit_mobile/features/premium/domain/repositories/premium_repository.dart';
import 'package:tailorfit_mobile/features/premium/presentation/state/premium_providers.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/repositories/rider_repository.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_location_service.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_shell_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_offers_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_profile_provider.dart';
import 'package:tailorfit_mobile/features/tailor/presentation/pages/tailor_shell_page.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/repositories/tailor_orders_repository.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/state/tailor_orders_providers.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/repositories/tailor_studio_repository.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/state/tailor_studio_providers.dart'
    as studio;

class _EmptyCustomerOrdersRepository implements CustomerOrdersRepository {
  const _EmptyCustomerOrdersRepository();

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) =>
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
  Future<OrderTimeline> confirmReceipt(String orderId) =>
      throw UnimplementedError();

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

class _EmptyTailorOrdersRepository implements TailorOrdersRepository {
  const _EmptyTailorOrdersRepository();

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
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<OrderDetail> getOrderDetail(String orderId) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) =>
      throw UnimplementedError();

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTracking> getOrderTracking(String orderId) =>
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

class _EmptyEarningsRepository implements EarningsRepository {
  const _EmptyEarningsRepository();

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

  @override
  Future<TailorDebt> getTailorDebt() async => const TailorDebt(
        tailorUserId: 'tailor-1',
        owedMinor: 0,
        currency: 'NGN',
        entries: [],
      );
}

class _EmptyTailorStudioRepository implements TailorStudioRepository {
  const _EmptyTailorStudioRepository();

  @override
  Future<TailorProfile?> getMyProfile() async => null;

  @override
  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input) =>
      throw UnimplementedError();

  @override
  Future<void> uploadShowcasePhoto(PickedUploadFile file) =>
      throw UnimplementedError();

  @override
  Future<void> deleteShowcasePhoto(String photoId) =>
      throw UnimplementedError();

  @override
  Future<void> uploadKycDocument({
    required KycDocumentType type,
    required PickedUploadFile file,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> deleteKycDocument(String documentId) =>
      throw UnimplementedError();

  @override
  Future<TailorProfile> submitKyc() => throw UnimplementedError();

  @override
  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const TailorDesignPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<TailorDesign> getMyDesign(String designId) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> createDesign(SaveDesignInput input) =>
      throw UnimplementedError();

  @override
  Future<void> uploadDesignVideo({
    required String designId,
    required PickedUploadFile file,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> deleteDesignVideo(String designId) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> updateDesign(String designId, SaveDesignInput input) =>
      throw UnimplementedError();

  @override
  Future<void> archiveDesign(String designId) => throw UnimplementedError();

  @override
  Future<void> uploadDesignPhoto({
    required String designId,
    required PickedUploadFile file,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  }) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> publishDesign(String designId) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> unpublishDesign(String designId) =>
      throw UnimplementedError();
}

class _EmptyCatalogueRepository implements CatalogueRepository {
  const _EmptyCatalogueRepository();

  PagedResult<T> _empty<T>() =>
      PagedResult<T>(items: <T>[], page: 1, pageSize: 20, total: 0);

  @override
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<DesignDetail> getDesignDetail(String designId) =>
      throw UnimplementedError();

  @override
  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<TailorPublicProfile> getTailorProfile(String tailorId) =>
      throw UnimplementedError();

  @override
  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();
}

class _EmptyRiderLocationService implements RiderLocationService {
  const _EmptyRiderLocationService();

  @override
  Future<RiderLocationPermissionState> checkPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderLocationPermissionState> requestPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderCoords?> getCurrentCoordinates() async => null;

  @override
  Future<void> startForegroundSession() async {}

  @override
  Future<void> stopForegroundSession() async {}
}

class _EmptyRiderRepository implements RiderRepository {
  const _EmptyRiderRepository();

  @override
  Future<List<GoodsToPassOn>> listGoodsToPassOn() async => const [];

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
  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const RiderTripPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<RiderTrip> getTrip(String tripId) => throw UnimplementedError();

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

  @override
  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}

class _EmptyPremiumRepository implements PremiumRepository {
  const _EmptyPremiumRepository();

  @override
  Future<PremiumSubscription> getMySubscription() async =>
      const PremiumSubscription(
        isPremium: false,
        status: PremiumStatus.none,
        available: false,
        priceMinor: 250000,
        currency: 'NGN',
        freeScansPerMonth: 3,
        canCancel: false,
        hasPendingCheckout: false,
      );

  @override
  Future<ScanQuota> getMyScanQuota() async => ScanQuota(
        isPremium: false,
        freeScansPerMonth: 3,
        extraScansThisMonth: 0,
        usedThisMonth: 0,
        remaining: 3,
        resetsAtUtc: DateTime.utc(2027, 1, 1),
      );

  @override
  Future<PremiumCheckout> startCheckout() => throw UnimplementedError();

  @override
  Future<PremiumSubscription> cancelRenewal() => throw UnimplementedError();

  @override
  Future<PremiumManageLink> getManageLink() => throw UnimplementedError();
}

class _EmptyPopupRepository implements PopupRepository {
  const _EmptyPopupRepository();

  @override
  Future<List<AppPopup>> getMyActivePopups() async => const [];

  @override
  Future<List<AppPopup>> getMyPromoBanners() async => const [];

  @override
  Future<void> dismissPopup(String popupId) async {}

  @override
  Future<void> submitResponse(
    String popupId,
    List<PopupAnswerInput> answers,
  ) async {}
}

const _status = DueDiligenceStatus(
  userId: 'u-1',
  role: 'Customer',
  level: DueDiligenceLevel.none,
  missing: [],
  nextOfKin: null,
  guarantors: [],
  guarantorsRequired: 2,
  canRiderGoOnline: false,
);

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('the customer shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          catalogueRepositoryProvider
              .overrideWithValue(const _EmptyCatalogueRepository()),
          customerOrdersRepositoryProvider
              .overrideWithValue(const _EmptyCustomerOrdersRepository()),
          premiumRepositoryProvider
              .overrideWithValue(const _EmptyPremiumRepository()),
          popupRepositoryProvider
              .overrideWithValue(const _EmptyPopupRepository()),
          measurementSetsProvider
              .overrideWith((ref) async => const <MeasurementSetSummary>[]),
          myScansProvider.overrideWith((ref) async => const <ScanResult>[]),
          hasBodyScanConsentProvider.overrideWith((ref) async => true),
          dueDiligenceStatusProvider.overrideWith((ref) async => _status),
        ],
        child: const MaterialApp(home: CustomerShellPage()),
      ),
    );
    await tester.pump();
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });

  testWidgets('the tailor shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          studio.tailorStudioRepositoryProvider
              .overrideWithValue(const _EmptyTailorStudioRepository()),
          studio.tailorProfileProvider.overrideWith((ref) async => null),
          tailorOrdersRepositoryProvider
              .overrideWithValue(const _EmptyTailorOrdersRepository()),
          earningsRepositoryProvider
              .overrideWithValue(const _EmptyEarningsRepository()),
          popupRepositoryProvider
              .overrideWithValue(const _EmptyPopupRepository()),
          dueDiligenceStatusProvider.overrideWith((ref) async => _status),
        ],
        child: const MaterialApp(home: TailorShellPage()),
      ),
    );
    await tester.pump();
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });

  testWidgets('the rider shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          riderRepositoryProvider
              .overrideWithValue(const _EmptyRiderRepository()),
          riderLocationServiceProvider
              .overrideWithValue(const _EmptyRiderLocationService()),
          riderOfferPollIntervalProvider
              .overrideWithValue(const Duration(hours: 1)),
          riderOfferAlertCallbackProvider.overrideWithValue(() async {}),
          earningsRepositoryProvider
              .overrideWithValue(const _EmptyEarningsRepository()),
          popupRepositoryProvider
              .overrideWithValue(const _EmptyPopupRepository()),
          dueDiligenceStatusProvider.overrideWith((ref) async => _status),
          myTermsStatusProvider.overrideWith(
            (ref) async => const MyTermsStatus(
              allAccepted: true,
              pending: [],
              accepted: [],
            ),
          ),
        ],
        child: const MaterialApp(home: RiderShellPage()),
      ),
    );
    await tester.pump();
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });
}
