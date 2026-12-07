import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/onboarding/domain/repositories/onboarding_repository.dart';
import 'package:tailorfit_mobile/features/onboarding/presentation/pages/onboarding_page.dart';
import 'package:tailorfit_mobile/features/onboarding/presentation/state/onboarding_provider.dart';

class _FakeOnboardingRepo implements OnboardingRepository {
  bool completed = false;

  @override
  Future<bool> hasCompletedOnboarding() async => completed;

  @override
  Future<void> markCompleted() async => completed = true;
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('OnboardingPage advances across 3 slides and marks completed',
      (tester) async {
    final repo = _FakeOnboardingRepo();
    final router = GoRouter(
      initialLocation: '/onboarding',
      routes: [
        GoRoute(
            path: '/onboarding', builder: (_, __) => const OnboardingPage()),
        GoRoute(
          path: '/register',
          builder: (_, __) => const Scaffold(body: Text('Register Target')),
        ),
        GoRoute(
          path: '/login',
          builder: (_, __) => const Scaffold(body: Text('Login Target')),
        ),
      ],
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [onboardingRepositoryProvider.overrideWithValue(repo)],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Measure With Confidence'), findsOneWidget);
    await tester.tap(find.text('Next'));
    await tester.pumpAndSettle();
    expect(find.text('Discover Master Tailors'), findsOneWidget);

    await tester.tap(find.text('Next'));
    await tester.pumpAndSettle();
    expect(find.text('Track Every Stitch'), findsOneWidget);
    expect(find.text('Create Account'), findsOneWidget);

    await tester.tap(find.text('Create Account'));
    await tester.pumpAndSettle();
    expect(repo.completed, isTrue);
    expect(find.text('Register Target'), findsOneWidget);
  });
}
