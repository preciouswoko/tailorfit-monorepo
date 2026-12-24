import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../core/observability/observability_providers.dart';
import '../../core/observability/route_breadcrumb_observer.dart';
import '../../features/account/presentation/pages/edit_profile_page.dart';
import '../../features/auth/presentation/pages/login_page.dart';
import '../../features/auth/presentation/pages/password_reset_confirm_page.dart';
import '../../features/auth/presentation/pages/password_reset_request_page.dart';
import '../../features/auth/presentation/pages/register_page.dart';
import '../../features/auth/presentation/pages/splash_page.dart';
import '../../features/auth/presentation/pages/verify_login_page.dart';
import '../../features/auth/presentation/state/auth_controller.dart';
import '../../features/browse/domain/entities/catalogue_entities.dart';
import '../../features/browse/presentation/pages/product_detail_page.dart';
import '../../features/browse/presentation/pages/tailor_profile_page.dart';
import '../../features/cart/presentation/pages/cart_page.dart';
import '../../features/checkout/presentation/pages/new_order_page.dart';
import '../../features/compliance/domain/entities/due_diligence.dart';
import '../../features/compliance/presentation/pages/customer_kyc_page.dart';
import '../../features/compliance/presentation/pages/guarantor_form_page.dart';
import '../../features/compliance/presentation/pages/guarantors_page.dart';
import '../../features/compliance/presentation/pages/next_of_kin_page.dart';
import '../../features/customer/presentation/pages/customer_shell_page.dart';
import '../../features/custom_requests/domain/entities/custom_request_entities.dart';
import '../../features/custom_requests/presentation/pages/create_custom_request_page.dart';
import '../../features/custom_requests/presentation/pages/customer_custom_request_detail_page.dart';
import '../../features/custom_requests/presentation/pages/customer_custom_requests_page.dart';
import '../../features/custom_requests/presentation/pages/tailor_custom_request_detail_page.dart';
import '../../features/custom_requests/presentation/pages/tailor_custom_requests_board_page.dart';
import '../../features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import '../../features/customer_orders/presentation/pages/delivery_code_setting_page.dart';
import '../../features/design_ideas/domain/entities/design_idea_entities.dart';
import '../../features/design_ideas/presentation/pages/fabric_design_ideas_page.dart';
import '../../features/earnings/presentation/pages/payout_account_form_page.dart';
import '../../features/legal/presentation/pages/terms_reaccept_page.dart';
import '../../features/measure/domain/entities/measurement_entities.dart';
import '../../features/measure/presentation/pages/manual_measurement_page.dart';
import '../../features/measure/presentation/pages/measure_tab_page.dart';
import '../../features/measure/presentation/pages/measurement_history_page.dart';
import '../../features/measure/presentation/pages/quick_scan_page.dart';
import '../../features/notifications/presentation/pages/notifications_page.dart';
import '../../features/onboarding/presentation/pages/onboarding_page.dart';
import '../../features/onboarding/presentation/state/onboarding_provider.dart';
import '../../features/premium/presentation/pages/premium_page.dart';
import '../../features/privacy/presentation/pages/delete_account_page.dart';
import '../../features/privacy/presentation/pages/privacy_page.dart';
import '../../features/rider/domain/entities/rider_entities.dart';
import '../../features/rider/presentation/pages/rider_handover_page.dart';
import '../../features/rider/presentation/pages/rider_onboarding_page.dart';
import '../../features/rider/presentation/pages/rider_shell_page.dart';
import '../../features/rider/presentation/pages/rider_trip_detail_page.dart';
import '../../features/security/presentation/pages/devices_page.dart';
import '../../features/security/presentation/pages/security_alerts_page.dart';
import '../../features/support/presentation/pages/support_center_page.dart';
import '../../features/tailor/presentation/pages/tailor_shell_page.dart';
import '../../features/tailor_matching/presentation/pages/find_tailor_page.dart';
import '../../features/tailor_orders/presentation/pages/tailor_order_detail_page.dart';
import '../../features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import '../../features/tailor_studio/presentation/pages/tailor_design_form_page.dart';
import '../../features/tailor_studio/presentation/pages/tailor_kyc_page.dart';
import '../../features/tailor_studio/presentation/pages/tailor_profile_form_page.dart';
import '../../features/tailor_studio/presentation/pages/tailor_showcase_photos_page.dart';
import '../../features/vouchers/presentation/pages/create_tailor_voucher_page.dart';
import '../../features/vouchers/presentation/pages/customer_vouchers_page.dart';
import '../../features/vouchers/presentation/pages/tailor_vouchers_page.dart';
import '../../features/wishlist/presentation/pages/wishlist_page.dart';

/// Pure redirect function so role and gate routing can be unit tested directly.
String? resolveAppRedirect({
  required AuthState authState,
  required bool onboardingCompleted,
  required String location,
}) {
  const publicRoutes = {
    '/onboarding',
    '/login',
    '/register',
    '/password-reset',
    '/password-reset/confirm',
  };

  switch (authState.status) {
    case AuthStatus.initializing:
      if (location == '/splash' || location == '/password-reset/confirm') {
        return null;
      }
      return '/splash';

    case AuthStatus.unauthenticated:
      if (!onboardingCompleted && location == '/splash') {
        return '/onboarding';
      }
      if (publicRoutes.contains(location)) return null;
      return onboardingCompleted ? '/login' : '/onboarding';

    case AuthStatus.challengeRequired:
      return location == '/login/verify' ? null : '/login/verify';

    case AuthStatus.termsRequired:
      return location == '/legal/reaccept' ? null : '/legal/reaccept';

    case AuthStatus.authenticated:
      final targetShell = authState.session?.role.shellRoute;
      if (targetShell == null) return '/login';
      if (location == targetShell ||
          location.startsWith('$targetShell/') ||
          location.startsWith('/profile/') ||
          location == '/notifications' ||
          location == '/support') {
        return null;
      }
      return targetShell;
  }
}

class _RouterRefreshNotifier extends ChangeNotifier {
  void refresh() => notifyListeners();
}

final appRouterProvider = Provider<GoRouter>((ref) {
  final refreshNotifier = _RouterRefreshNotifier();
  ref
    ..listen<AuthState>(
      authControllerProvider,
      (_, __) => refreshNotifier.refresh(),
    )
    ..listen<bool>(
      onboardingCompletedProvider,
      (_, __) => refreshNotifier.refresh(),
    )
    ..onDispose(refreshNotifier.dispose);

  final crashReporter = ref.watch(crashReporterProvider);
  late final GoRouter router;
  router = GoRouter(
    initialLocation: '/splash',
    refreshListenable: refreshNotifier,
    observers: [
      RouteBreadcrumbObserver(
        crashReporter,
        currentTemplateProvider: () => goRouterCurrentTemplate(router),
      ),
    ],
    redirect: (_, state) => resolveAppRedirect(
      authState: ref.read(authControllerProvider),
      onboardingCompleted: ref.read(onboardingCompletedProvider),
      location: state.matchedLocation,
    ),
    routes: [
      GoRoute(path: '/splash', builder: (_, __) => const SplashPage()),
      GoRoute(path: '/onboarding', builder: (_, __) => const OnboardingPage()),
      GoRoute(path: '/login', builder: (_, __) => const LoginPage()),
      GoRoute(
        path: '/login/verify',
        builder: (_, __) => const VerifyLoginPage(),
      ),
      GoRoute(path: '/register', builder: (_, __) => const RegisterPage()),
      GoRoute(
        path: '/password-reset',
        builder: (_, __) => const PasswordResetRequestPage(),
      ),
      GoRoute(
        path: '/password-reset/confirm',
        builder: (_, state) => PasswordResetConfirmPage(
          initialToken: state.uri.queryParameters['token'],
        ),
      ),
      GoRoute(
        path: '/legal/reaccept',
        builder: (_, __) => const TermsReacceptPage(),
      ),
      GoRoute(
        path: '/customer',
        builder: (_, state) => CustomerShellPage(
          initialTab: state.uri.queryParameters['tab'],
        ),
      ),
      GoRoute(
        path: '/customer/delivery-code',
        builder: (_, __) => const DeliveryCodeSettingPage(),
      ),
      GoRoute(
        path: '/customer/kyc',
        builder: (_, __) => const CustomerKycPage(),
      ),
      GoRoute(
        path: '/customer/premium',
        builder: (_, __) => const PremiumPage(),
      ),
      GoRoute(
        path: '/customer/find-tailor',
        builder: (_, __) => const FindTailorPage(),
      ),
      GoRoute(
        path: '/customer/wishlist',
        builder: (_, __) => const WishlistPage(),
      ),
      GoRoute(
        path: '/customer/custom-requests',
        builder: (_, __) => const CustomerCustomRequestsPage(),
      ),
      GoRoute(
        path: '/customer/custom-requests/new',
        builder: (_, state) => CreateCustomRequestPage(
          designIdea: state.extra is DesignIdeaRequestDraft
              ? state.extra as DesignIdeaRequestDraft
              : null,
        ),
      ),
      GoRoute(
        path: '/customer/design-ideas',
        builder: (_, __) => const FabricDesignIdeasPage(),
      ),
      GoRoute(
        path: '/customer/custom-requests/:requestId',
        builder: (_, state) => CustomerCustomRequestDetailPage(
          requestId: state.pathParameters['requestId']!,
        ),
      ),
      GoRoute(
        path: '/customer/designs/:designId',
        builder: (_, state) => ProductDetailPage(
          designId: state.pathParameters['designId']!,
          designIdeaId: state.uri.queryParameters['designIdeaId'],
        ),
      ),
      GoRoute(
        path: '/customer/tailors/:tailorId',
        builder: (_, state) => TailorProfilePage(
          tailorId: state.pathParameters['tailorId']!,
        ),
      ),
      GoRoute(
        path: '/customer/cart',
        builder: (_, __) => const CartPage(),
      ),
      GoRoute(
        path: '/customer/orders/new',
        builder: (_, state) => NewOrderPage(
          design: state.extra is DesignIdeaOrderArgs
              ? (state.extra as DesignIdeaOrderArgs).design
              : state.extra is DesignDetail
                  ? state.extra as DesignDetail
                  : null,
          designIdeaId: state.extra is DesignIdeaOrderArgs
              ? (state.extra as DesignIdeaOrderArgs).designIdeaId
              : null,
          customQuote: state.extra is CustomQuoteCheckoutArgs
              ? state.extra as CustomQuoteCheckoutArgs
              : null,
        ),
      ),
      GoRoute(
        path: '/customer/orders/:orderId',
        builder: (_, state) => CustomerOrderDetailPage(
          orderId: state.pathParameters['orderId']!,
        ),
      ),
      GoRoute(
        path: '/customer/measure',
        builder: (_, __) => const MeasurePage(),
      ),
      GoRoute(
        path: '/customer/measure/manual',
        builder: (_, state) => ManualMeasurementPage(
          existingSet: state.extra is MeasurementSetSummary
              ? state.extra as MeasurementSetSummary
              : null,
        ),
      ),
      GoRoute(
        path: '/customer/measure/sets/:setId/history',
        builder: (_, state) => MeasurementHistoryPage(
          setId: state.pathParameters['setId']!,
        ),
      ),
      GoRoute(
        path: '/customer/measure/scan',
        builder: (_, state) => QuickScanPage(
          initialTargetSet: state.extra is MeasurementSetSummary
              ? state.extra as MeasurementSetSummary
              : null,
        ),
      ),
      GoRoute(
        path: '/customer/vouchers',
        builder: (_, __) => const CustomerVouchersPage(),
      ),
      GoRoute(
        path: '/tailor',
        builder: (_, state) => TailorShellPage(
          initialTab: state.uri.queryParameters['tab'],
          initialOrdersSegment: state.uri.queryParameters['segment'],
        ),
      ),
      GoRoute(
        path: '/tailor/orders/:orderId',
        builder: (_, state) => TailorOrderDetailPage(
          orderId: state.pathParameters['orderId']!,
        ),
      ),
      GoRoute(
        path: '/tailor/custom-requests',
        builder: (_, __) => const TailorCustomRequestsBoardPage(),
      ),
      GoRoute(
        path: '/tailor/custom-requests/:requestId',
        builder: (_, state) => TailorCustomRequestDetailPage(
          requestId: state.pathParameters['requestId']!,
        ),
      ),
      GoRoute(
        path: '/tailor/profile',
        builder: (_, state) => TailorProfileFormPage(
          existingProfile: state.extra is TailorProfile
              ? state.extra as TailorProfile
              : null,
        ),
      ),
      GoRoute(
        path: '/tailor/photos',
        builder: (_, __) => const TailorShowcasePhotosPage(),
      ),
      GoRoute(
        path: '/tailor/vouchers',
        builder: (_, __) => const TailorVouchersPage(),
      ),
      GoRoute(
        path: '/tailor/vouchers/new',
        builder: (_, __) => const CreateTailorVoucherPage(),
      ),
      GoRoute(
        path: '/tailor/kyc',
        builder: (_, __) => const TailorKycPage(),
      ),
      GoRoute(
        path: '/tailor/catalogue/new',
        builder: (_, __) => const TailorDesignFormPage(),
      ),
      GoRoute(
        path: '/tailor/catalogue/:designId',
        builder: (_, state) => TailorDesignFormPage(
          designId: state.pathParameters['designId'],
          initialDesign:
              state.extra is TailorDesign ? state.extra as TailorDesign : null,
        ),
      ),
      GoRoute(
        path: '/rider',
        builder: (_, state) => RiderShellPage(
          initialTab: state.uri.queryParameters['tab'],
          offerTripId: state.uri.queryParameters['offerTripId'],
          orderId: state.uri.queryParameters['orderId'],
        ),
      ),
      GoRoute(
        path: '/rider/onboarding',
        builder: (_, __) => const RiderOnboardingPage(),
      ),
      GoRoute(
        path: '/rider/trips/:tripId',
        builder: (_, state) => RiderTripDetailPage(
          tripId: state.pathParameters['tripId']!,
          initialTrip:
              state.extra is RiderTrip ? state.extra as RiderTrip : null,
        ),
      ),
      GoRoute(
        path: '/rider/trips/:tripId/handover/:stage',
        builder: (_, state) => RiderHandoverPage(
          tripId: state.pathParameters['tripId']!,
          stage: HandoverStage.tryFromApi(state.pathParameters['stage']) ??
              HandoverStage.pickup,
          initialTrip:
              state.extra is RiderTrip ? state.extra as RiderTrip : null,
        ),
      ),
      GoRoute(
        path: '/profile/edit',
        builder: (_, __) => const EditProfilePage(),
      ),
      GoRoute(
        path: '/profile/next-of-kin',
        builder: (_, __) => const NextOfKinPage(),
      ),
      GoRoute(
        path: '/profile/guarantors',
        builder: (_, __) => const GuarantorsPage(),
      ),
      GoRoute(
        path: '/profile/guarantors/form',
        builder: (_, state) => GuarantorFormPage(
          existing: state.extra is Guarantor ? state.extra as Guarantor : null,
        ),
      ),
      GoRoute(
        path: '/profile/devices',
        builder: (_, __) => const DevicesPage(),
      ),
      GoRoute(
        path: '/notifications',
        builder: (_, __) => const NotificationsPage(),
      ),
      GoRoute(
        path: '/support',
        builder: (_, __) => const SupportCenterPage(),
      ),
      GoRoute(
        path: '/profile/privacy',
        builder: (_, __) => const PrivacyPage(),
      ),
      GoRoute(
        path: '/profile/privacy/delete-account',
        builder: (_, __) => const DeleteAccountPage(),
      ),
      GoRoute(
        path: '/profile/security',
        builder: (_, __) => const SecurityAlertsPage(),
      ),
      GoRoute(
        path: '/profile/payout-account',
        builder: (_, __) => const PayoutAccountFormPage(),
      ),
    ],
  );
  return router;
});
