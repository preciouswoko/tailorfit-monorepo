import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';

import 'package:tailorfit_mobile/features/onboarding/domain/entities/onboarding_slide.dart';
import 'package:tailorfit_mobile/features/onboarding/presentation/pages/onboarding_page.dart';
import 'package:tailorfit_mobile/features/onboarding/presentation/state/onboarding_slides_provider.dart';
import 'package:tailorfit_mobile/features/popups/domain/entities/app_popup.dart';
import 'package:tailorfit_mobile/features/popups/presentation/state/popup_providers.dart';
import 'package:tailorfit_mobile/features/popups/presentation/widgets/popup_modal_host.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeOnboardingRepo implements OnboardingContentRepository {
  final List<OnboardingSlide> slides;
  final bool shouldThrow;

  _FakeOnboardingRepo({this.slides = const [], this.shouldThrow = false});

  @override
  Future<List<OnboardingSlide>> fetchSlides() async {
    if (shouldThrow) throw Exception('offline');
    return slides;
  }
}

class _FakePopupRepo implements PopupRepository {
  final List<AppPopup> popups;
  final List<String> dismissedIds = [];

  _FakePopupRepo(this.popups);

  @override
  Future<List<AppPopup>> getMyActivePopups() async => popups;

  @override
  Future<List<AppPopup>> getMyPromoBanners() async => popups;

  @override
  Future<void> dismissPopup(String popupId) async {
    dismissedIds.add(popupId);
  }

  @override
  Future<void> submitResponse(
    String popupId,
    List<PopupAnswerInput> answers,
  ) async {}
}

void main() {
  group('Onboarding image slides', () {
    testWidgets('renders pure image slides uploaded from Admin Portal',
        (tester) async {
      final repo = _FakeOnboardingRepo(
        slides: const [
          OnboardingSlide(
            slideId: 'OBS-1',
            imageUrl: 'https://cdn.example/slide-1.png',
          ),
          OnboardingSlide(
            slideId: 'OBS-2',
            imageUrl: 'https://cdn.example/slide-2.png',
            badge: 'Custom Fit',
            title: 'Bespoke Tailoring',
            description: 'Crafted to your exact measurements.',
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            onboardingContentRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const OnboardingPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // Slide 1 is a pure image slide (no text below).
      expect(find.byKey(const Key('onboarding_pure_image_OBS-1')), findsOneWidget);
      expect(find.text('Measure With Confidence'), findsNothing);

      // Advance to Slide 2 (image + optional text).
      await tester.tap(find.text('Next'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('onboarding_hero_image_OBS-2')), findsOneWidget);
      expect(find.text('Bespoke Tailoring'), findsOneWidget);
      expect(find.text('Create Account'), findsOneWidget);
    });

    testWidgets('falls back cleanly to default slides when offline or empty',
        (tester) async {
      final repo = _FakeOnboardingRepo(shouldThrow: true);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            onboardingContentRepositoryProvider.overrideWithValue(repo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const OnboardingPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Measure With Confidence'), findsOneWidget);
    });
  });

  group('Targeted in-app popup modal', () {
    testWidgets('shows active popup and records dismissal on close',
        (tester) async {
      final repo = _FakePopupRepo(const [
        AppPopup(
          popupId: 'POP-1',
          name: 'Festive Promo',
          title: 'Holiday Fitting Open',
          body: 'Book your festive outfit early.',
          ctaLabel: 'Explore',
          ctaRoute: '/customer/find-tailor',
        ),
      ]);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [popupRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const PopupModalHost(
              child: Scaffold(body: Center(child: Text('HOME_BODY'))),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('popup_modal_POP-1')), findsOneWidget);
      expect(find.text('Holiday Fitting Open'), findsOneWidget);

      await tester.tap(find.byKey(const Key('popup_close_button')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('popup_modal_POP-1')), findsNothing);
      expect(repo.dismissedIds, ['POP-1']);
    });

    testWidgets('navigates to safe in-app route and dismisses on CTA tap',
        (tester) async {
      final repo = _FakePopupRepo(const [
        AppPopup(
          popupId: 'POP-2',
          name: 'Custom Design Promo',
          title: 'Drop Your Own Design',
          ctaLabel: 'Try Now',
          ctaRoute: '/customer/custom-requests/new',
        ),
      ]);

      final router = GoRouter(
        initialLocation: '/home',
        routes: [
          GoRoute(
            path: '/home',
            builder: (_, __) => const PopupModalHost(
              child: Scaffold(body: Text('SHELL')),
            ),
          ),
          GoRoute(
            path: '/customer/custom-requests/new',
            builder: (_, __) => const Scaffold(body: Text('TARGET_ROUTE')),
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [popupRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('popup_cta_button')));
      await tester.pumpAndSettle();

      expect(find.text('TARGET_ROUTE'), findsOneWidget);
      expect(repo.dismissedIds, ['POP-2']);
    });
  });
}
