import 'dart:typed_data';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/customer_home_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/domain/services/scan_photo_capture_service.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/measure_tab_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/quick_scan_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/premium/domain/entities/premium_entities.dart';
import 'package:tailorfit_mobile/features/premium/domain/repositories/premium_repository.dart';
import 'package:tailorfit_mobile/features/premium/presentation/pages/premium_page.dart';
import 'package:tailorfit_mobile/features/premium/presentation/state/premium_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

PremiumSubscription _sub({
  bool isPremium = false,
  PremiumStatus status = PremiumStatus.none,
  DateTime? premiumUntilUtc,
  DateTime? renewsAtUtc,
  bool available = true,
  int priceMinor = 250000,
  int freeScansPerMonth = 3,
  bool canCancel = false,
  bool hasPendingCheckout = false,
}) {
  return PremiumSubscription(
    isPremium: isPremium,
    status: status,
    premiumUntilUtc: premiumUntilUtc,
    renewsAtUtc: renewsAtUtc,
    available: available,
    priceMinor: priceMinor,
    currency: 'NGN',
    freeScansPerMonth: freeScansPerMonth,
    canCancel: canCancel,
    hasPendingCheckout: hasPendingCheckout,
  );
}

ScanQuota _quota({
  bool isPremium = false,
  int freeScansPerMonth = 3,
  int extraScansThisMonth = 0,
  int usedThisMonth = 1,
  int? remaining = 2,
  DateTime? resetsAtUtc,
}) {
  return ScanQuota(
    isPremium: isPremium,
    freeScansPerMonth: freeScansPerMonth,
    extraScansThisMonth: extraScansThisMonth,
    usedThisMonth: usedThisMonth,
    remaining: remaining,
    resetsAtUtc: resetsAtUtc ?? DateTime.utc(2027, 1, 1),
  );
}

class _FakePremiumRepo implements PremiumRepository {
  List<PremiumSubscription> pollSequence;
  int _getSubCalls = 0;
  ScanQuota quota;
  int quotaCalls = 0;
  int cancelCalls = 0;
  Object? getSubError;

  _FakePremiumRepo({
    required List<PremiumSubscription> subscriptions,
    ScanQuota? quota,
    this.getSubError,
  })  : pollSequence = subscriptions,
        quota = quota ?? _quota();

  @override
  Future<PremiumSubscription> getMySubscription() async {
    if (getSubError != null) throw getSubError!;
    final index = _getSubCalls < pollSequence.length
        ? _getSubCalls
        : pollSequence.length - 1;
    _getSubCalls++;
    return pollSequence[index];
  }

  @override
  Future<PremiumCheckout> startCheckout() async {
    return const PremiumCheckout(
      reference: 'SUB-REF-1',
      authorizationUrl: 'https://checkout.paystack.com/sub-1',
      accessCode: 'acc_1',
      amountMinor: 250000,
      currency: 'NGN',
    );
  }

  @override
  Future<PremiumSubscription> cancelRenewal() async {
    cancelCalls++;
    final updated = _sub(
      isPremium: true,
      status: PremiumStatus.nonRenewing,
      premiumUntilUtc: DateTime.utc(2027, 1, 15),
      canCancel: false,
    );
    pollSequence = [updated];
    _getSubCalls = 0;
    return updated;
  }

  @override
  Future<PremiumManageLink> getManageLink() async =>
      const PremiumManageLink(url: 'https://paystack.com/manage/sub-1');

  @override
  Future<ScanQuota> getMyScanQuota() async {
    quotaCalls++;
    return quota;
  }
}

class _FakeExternalLauncher implements PremiumExternalLauncher {
  String? lastUrl;

  @override
  Future<bool> openExternalUrl(String url) async {
    lastUrl = url;
    return true;
  }
}

class _StubCatalogueRepo implements CatalogueRepository {
  @override
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const PagedResult(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      const PagedResult(items: [], page: 1, pageSize: 20, total: 0);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _StubMeasurementRepo implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => const [];

  @override
  Future<MeasurementReminder> getReminder() async => const MeasurementReminder(
        enabled: true,
        serviceEnabled: true,
        intervalDays: 180,
        isDue: false,
      );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeCaptureService implements ScanPhotoCaptureService {
  @override
  Future<CapturedScanPhoto> capturePhoto({
    required ScanPhotoPose pose,
    CameraController? controller,
  }) async =>
      CapturedScanPhoto(pose: pose, bytes: Uint8List.fromList([1, 2, 3]));
}

class _FakeScanRepo implements ScanRepository {
  Object? createScanError;
  ScanResult? polledScan;

  _FakeScanRepo({this.createScanError, this.polledScan});

  @override
  Future<bool> hasCurrentBodyScanConsent() async => true;

  @override
  Future<List<ScanResult>> getMyScans() async => const [];

  @override
  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) async {
    if (createScanError != null) throw createScanError!;
    return const CreateScanUploadUrls(
      scanId: 'SCN-1',
      frontUploadUrl: 'https://r2.test/front',
      sideUploadUrl: 'https://r2.test/side',
      status: 'AwaitingUpload',
    );
  }

  @override
  Future<void> uploadScanPhotosAndCleanUp({
    required String frontUploadUrl,
    required String sideUploadUrl,
    required CapturedScanPhoto frontPhoto,
    required CapturedScanPhoto sidePhoto,
  }) async {}

  @override
  Future<void> dispatchScan(String scanId) async {}

  @override
  Future<ScanResult> getScan(String scanId) async =>
      polledScan ??
      ScanResult(
        scanId: scanId,
        status: 'Failed',
        isEstimate: true,
        errorMessage: 'Could not detect full body.',
        createdAtUtc: DateTime.utc(2026, 12, 12),
      );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('Home Premium card and badge', () {
    testWidgets('hides card when available is false', (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: false, available: false)],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            catalogueRepositoryProvider.overrideWithValue(_StubCatalogueRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: CustomerHomePage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('home_premium_card')), findsNothing);
      expect(find.byKey(const Key('home_premium_badge')), findsNothing);
    });

    testWidgets('shows card when free and available', (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(isPremium: false, available: true, priceMinor: 250000),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            catalogueRepositoryProvider.overrideWithValue(_StubCatalogueRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: CustomerHomePage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('home_premium_card')), findsOneWidget);
      expect(find.text('TailorFit Premium'), findsOneWidget);
      expect(find.text('Unlimited body scans'), findsOneWidget);
      expect(find.text('₦2,500/month'), findsOneWidget);
      expect(find.text('Upgrade'), findsOneWidget);
      expect(find.byKey(const Key('home_premium_badge')), findsNothing);
    });

    testWidgets('shows Premium badge and hides upgrade card when Premium',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(
            isPremium: true,
            status: PremiumStatus.active,
            available: true,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            catalogueRepositoryProvider.overrideWithValue(_StubCatalogueRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: CustomerHomePage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('home_premium_badge')), findsOneWidget);
      expect(find.byKey(const Key('home_premium_card')), findsNothing);
    });
  });

  group('PremiumPage statuses & cancel flow', () {
    testWidgets('renders None status with price, comparison, and Upgrade CTA',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(
            isPremium: false,
            status: PremiumStatus.none,
            available: true,
            priceMinor: 250000,
            freeScansPerMonth: 3,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [premiumRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Upgrade for ₦2,500 a month'), findsOneWidget);
      expect(find.textContaining('3 free scans a month'), findsOneWidget);
      expect(
        find.textContaining('Renews monthly until you cancel'),
        findsOneWidget,
      );
    });

    testWidgets('renders Active status, opens manage link, and confirms cancel',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(
            isPremium: true,
            status: PremiumStatus.active,
            premiumUntilUtc: DateTime.utc(2027, 1, 15, 12),
            renewsAtUtc: DateTime.utc(2027, 1, 15, 12),
            canCancel: true,
          ),
        ],
      );
      final launcher = _FakeExternalLauncher();

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            premiumRepositoryProvider.overrideWithValue(repo),
            premiumExternalLauncherProvider.overrideWithValue(launcher),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.textContaining('Premium until 15 Jan 2027'), findsOneWidget);
      expect(find.textContaining('Renews on 15 Jan 2027'), findsOneWidget);

      await tester.tap(find.byKey(const Key('premium_change_card_button')));
      await tester.pumpAndSettle();
      expect(launcher.lastUrl, 'https://paystack.com/manage/sub-1');

      await tester
          .tap(find.byKey(const Key('premium_turn_off_renewal_button')));
      await tester.pumpAndSettle();
      expect(
        find.textContaining("You won't be charged again."),
        findsOneWidget,
      );

      await tester.tap(find.byKey(const Key('confirm_cancel_renewal_button')));
      await tester.pumpAndSettle();

      expect(repo.cancelCalls, 1);
      expect(
        find.textContaining("then you'll be back on free scans"),
        findsOneWidget,
      );
      expect(find.text('Upgrade again'), findsOneWidget);
    });

    testWidgets('renders NonRenewing status', (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(
            isPremium: true,
            status: PremiumStatus.nonRenewing,
            premiumUntilUtc: DateTime.utc(2027, 1, 15, 12),
            canCancel: false,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [premiumRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.textContaining("then you'll be back on free scans"),
        findsOneWidget,
      );
      expect(find.text('Upgrade again'), findsOneWidget);
    });

    testWidgets('renders PastDue status with warning banner and Change card',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(
            isPremium: true,
            status: PremiumStatus.pastDue,
            premiumUntilUtc: DateTime.utc(2027, 1, 18, 12),
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [premiumRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text("We couldn't renew Premium. Update your card to keep it."),
        findsOneWidget,
      );
      expect(find.text('Change card'), findsOneWidget);
    });

    testWidgets('renders offline error state when network drops',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [_sub()],
        getSubError: const NetworkFailure(),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [premiumRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.textContaining('internet'), findsOneWidget);
    });
  });

  group('Premium checkout polling', () {
    testWidgets('polling succeeds and shows Welcome to Premium',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(isPremium: false, status: PremiumStatus.none, available: true),
          _sub(
            isPremium: false,
            status: PremiumStatus.pending,
            hasPendingCheckout: true,
          ),
          _sub(
            isPremium: true,
            status: PremiumStatus.active,
            premiumUntilUtc: DateTime.utc(2027, 1, 15, 12),
            canCancel: true,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            premiumRepositoryProvider.overrideWithValue(repo),
            premiumPollIntervalProvider
                .overrideWithValue(const Duration(milliseconds: 1)),
            premiumPollMaxAttemptsProvider.overrideWithValue(5),
            premiumCheckoutLauncherProvider.overrideWithValue(
              (_, __, ___) async {},
            ),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('premium_upgrade_button')));
      await tester.pumpAndSettle();

      expect(find.text('Welcome to Premium'), findsOneWidget);
      expect(repo.quotaCalls, greaterThanOrEqualTo(1));
    });

    testWidgets('polling times out and offers Check again', (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(isPremium: false, status: PremiumStatus.none, available: true),
          _sub(
            isPremium: false,
            status: PremiumStatus.pending,
            hasPendingCheckout: true,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            premiumRepositoryProvider.overrideWithValue(repo),
            premiumPollIntervalProvider
                .overrideWithValue(const Duration(milliseconds: 1)),
            premiumPollMaxAttemptsProvider.overrideWithValue(2),
            premiumCheckoutLauncherProvider.overrideWithValue(
              (_, __, ___) async {},
            ),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('premium_upgrade_button')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          "We're still waiting for Paystack. We'll let you know when it's confirmed.",
        ),
        findsOneWidget,
      );
      expect(find.text('Check again'), findsOneWidget);
    });

    testWidgets('polling detects failed payment when status returns to None',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(isPremium: false, status: PremiumStatus.none, available: true),
          _sub(
            isPremium: false,
            status: PremiumStatus.none,
            hasPendingCheckout: false,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            premiumRepositoryProvider.overrideWithValue(repo),
            premiumPollIntervalProvider
                .overrideWithValue(const Duration(milliseconds: 1)),
            premiumPollMaxAttemptsProvider.overrideWithValue(3),
            premiumCheckoutLauncherProvider.overrideWithValue(
              (_, __, ___) async {},
            ),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('premium_upgrade_button')));
      await tester.pumpAndSettle();

      expect(
        find.text("Payment didn't go through. You weren't charged."),
        findsOneWidget,
      );
      expect(find.text('Try again'), findsOneWidget);
    });

    testWidgets(
        "polling offers Didn't finish paying? early and exits cleanly when tapped",
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [
          _sub(isPremium: false, status: PremiumStatus.none, available: true),
          _sub(
            isPremium: false,
            status: PremiumStatus.pending,
            hasPendingCheckout: true,
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            premiumRepositoryProvider.overrideWithValue(repo),
            premiumPollIntervalProvider
                .overrideWithValue(const Duration(seconds: 2)),
            premiumPollMaxAttemptsProvider.overrideWithValue(30),
            premiumPollBailoutAfterAttemptsProvider.overrideWithValue(1),
            premiumCheckoutLauncherProvider.overrideWithValue(
              (_, __, ___) async {},
            ),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const PremiumPage()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('premium_upgrade_button')));
      await tester.pump();
      await tester.pump();

      expect(find.text('Confirming your payment'), findsOneWidget);
      final bailoutBtn = find.byKey(const Key('premium_poll_bailout_button'));
      expect(bailoutBtn, findsOneWidget);
      expect(find.text("Didn't finish paying?"), findsOneWidget);

      await tester.tap(bailoutBtn);
      await tester.pump();
      // Advance past the pending delay so no test timer remains.
      await tester.pump(const Duration(seconds: 3));

      expect(find.text('Confirming your payment'), findsNothing);
      expect(find.byKey(const Key('premium_upgrade_button')), findsOneWidget);
    });
  });

  group('Measure tab quota & Quick Scan 402', () {
    testWidgets('shows free scans left line on Measure tab', (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: false, available: true)],
        quota: _quota(
          freeScansPerMonth: 3,
          usedThisMonth: 1,
          remaining: 2,
          resetsAtUtc: DateTime.utc(2027, 1, 1, 12),
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider
                .overrideWithValue(_StubMeasurementRepo()),
            scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: MeasureTabPage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text('2 of 3 free scans left this month · resets 1 Jan 2027'),
        findsOneWidget,
      );
      final quickScanButton = tester.widget<ElevatedButton>(
        find.byKey(const Key('measure_quick_scan_button')),
      );
      expect(quickScanButton.onPressed, isNotNull);
    });

    testWidgets(
        'disables Quick Scan at 0 left and shows Upgrade + manual entry',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: false, available: true)],
        quota: _quota(
          freeScansPerMonth: 3,
          usedThisMonth: 3,
          remaining: 0,
          resetsAtUtc: DateTime.utc(2027, 1, 1, 12),
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider
                .overrideWithValue(_StubMeasurementRepo()),
            scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: MeasureTabPage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      final quickScanButton = tester.widget<ElevatedButton>(
        find.byKey(const Key('measure_quick_scan_button')),
      );
      expect(quickScanButton.onPressed, isNull);
      expect(
        find.text("You've used this month's free scans."),
        findsOneWidget,
      );
      expect(find.text('Upgrade to Premium'), findsOneWidget);
      expect(
        find.text('You can still enter measurements by hand.'),
        findsOneWidget,
      );
    });

    testWidgets('shows Unlimited scans with Premium on Measure tab',
        (tester) async {
      final repo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: true, status: PremiumStatus.active)],
        quota: _quota(isPremium: true, remaining: null),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider
                .overrideWithValue(_StubMeasurementRepo()),
            scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
            premiumRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: MeasureTabPage()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Unlimited scans with Premium'), findsOneWidget);
    });

    testWidgets('402 from Quick Scan shows the upgrade limit card once',
        (tester) async {
      tester.view.physicalSize = const Size(430, 1400);
      tester.view.devicePixelRatio = 1.0;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      final premiumRepo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: false, available: true)],
        quota: _quota(remaining: 1),
      );
      final scanRepo = _FakeScanRepo(
        createScanError:
            const PaymentRequiredFailure('Free scans used up for this month.'),
      );

      final router = GoRouter(
        routes: [
          GoRoute(path: '/', builder: (_, __) => const QuickScanPage()),
          GoRoute(
            path: '/customer/premium',
            builder: (_, __) => const PremiumPage(),
          ),
          GoRoute(
            path: '/customer/measure/manual',
            builder: (_, __) => const Scaffold(body: Text('Manual')),
          ),
        ],
      );
      addTearDown(router.dispose);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider
                .overrideWithValue(_StubMeasurementRepo()),
            scanRepositoryProvider.overrideWithValue(scanRepo),
            scanPhotoCaptureServiceProvider
                .overrideWithValue(_FakeCaptureService()),
            premiumRepositoryProvider.overrideWithValue(premiumRepo),
          ],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('scan_height_field')),
        '175',
      );
      final frontBtn = find.byKey(const Key('capture_front_photo_button'));
      await tester.scrollUntilVisible(
        frontBtn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(frontBtn);
      await tester.pumpAndSettle();

      final sideBtn = find.byKey(const Key('capture_side_photo_button'));
      await tester.tap(sideBtn);
      await tester.pumpAndSettle();

      final submitBtn = find.byKey(const Key('submit_quick_scan_button'));
      await tester.scrollUntilVisible(
        submitBtn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('scan_quota_limit_card')), findsOneWidget);
      expect(find.byKey(const Key('quota_limit_upgrade_button')), findsOneWidget);
      expect(
        find.text("You've used this month's free scans."),
        findsOneWidget,
      );
      expect(
        find.text('You can still enter measurements by hand.'),
        findsOneWidget,
      );
    });

    testWidgets('failed scan refreshes scanQuotaProvider', (tester) async {
      tester.view.physicalSize = const Size(430, 1400);
      tester.view.devicePixelRatio = 1.0;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      final premiumRepo = _FakePremiumRepo(
        subscriptions: [_sub(isPremium: false, available: true)],
        quota: _quota(remaining: 2),
      );
      final scanRepo = _FakeScanRepo(
        polledScan: ScanResult(
          scanId: 'SCN-1',
          status: 'Failed',
          isEstimate: true,
          errorMessage: 'Could not detect full body.',
          createdAtUtc: DateTime.utc(2026, 12, 12),
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider
                .overrideWithValue(_StubMeasurementRepo()),
            scanRepositoryProvider.overrideWithValue(scanRepo),
            scanPhotoCaptureServiceProvider
                .overrideWithValue(_FakeCaptureService()),
            scanPollIntervalProvider
                .overrideWithValue(const Duration(milliseconds: 1)),
            premiumRepositoryProvider.overrideWithValue(premiumRepo),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const QuickScanPage()),
        ),
      );
      await tester.pumpAndSettle();

      final callsBefore = premiumRepo.quotaCalls;
      await tester.enterText(
        find.byKey(const Key('scan_height_field')),
        '175',
      );
      final frontBtn = find.byKey(const Key('capture_front_photo_button'));
      await tester.scrollUntilVisible(
        frontBtn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(frontBtn);
      await tester.pumpAndSettle();

      final sideBtn = find.byKey(const Key('capture_side_photo_button'));
      await tester.tap(sideBtn);
      await tester.pumpAndSettle();

      final submitBtn = find.byKey(const Key('submit_quick_scan_button'));
      await tester.scrollUntilVisible(
        submitBtn,
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();

      expect(premiumRepo.quotaCalls, greaterThan(callsBefore));
    });
  });
}
