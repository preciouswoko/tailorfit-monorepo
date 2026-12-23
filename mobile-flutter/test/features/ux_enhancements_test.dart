import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/observability/client_error_reporter.dart';
import 'package:tailorfit_mobile/core/security/app_lock_controller.dart';
import 'package:tailorfit_mobile/core/security/biometric_login_store.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/domain/repositories/auth_repository.dart';
import 'package:tailorfit_mobile/features/auth/presentation/pages/login_page.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/browse/presentation/widgets/customer_feature_icon_grid.dart';
import 'package:tailorfit_mobile/features/legal/domain/entities/legal_document.dart';
import 'package:tailorfit_mobile/features/legal/domain/repositories/legal_repository.dart';
import 'package:tailorfit_mobile/features/legal/presentation/state/legal_provider.dart';
import 'package:tailorfit_mobile/features/popups/domain/entities/app_popup.dart';
import 'package:tailorfit_mobile/features/popups/presentation/state/popup_providers.dart';
import 'package:tailorfit_mobile/features/popups/presentation/widgets/promo_banner_carousel.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/support/domain/entities/support_ticket.dart';
import 'package:tailorfit_mobile/features/support/domain/repositories/support_repository.dart';
import 'package:tailorfit_mobile/features/support/presentation/pages/support_center_page.dart';
import 'package:tailorfit_mobile/features/support/presentation/state/support_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';
import 'package:tailorfit_mobile/shared/themes/theme_mode_provider.dart';

class _FakeBiometric implements BiometricAuthenticator {
  @override
  Future<bool> isSupported() async => true;

  @override
  Future<bool> authenticate({required String reason}) async => true;
}

class _FakeBioStore implements BiometricLoginStore {
  final Map<UserRole, SavedBiometricCredential> _map = {};

  _FakeBioStore([List<SavedBiometricCredential> initial = const []]) {
    for (final c in initial) {
      _map[c.role] = c;
    }
  }

  @override
  Future<void> clearAll() async => _map.clear();

  @override
  Future<void> clearRole(UserRole role) async => _map.remove(role);

  @override
  Future<SavedBiometricCredential?> readAny() async =>
      _map.values.isEmpty ? null : _map.values.first;

  @override
  Future<SavedBiometricCredential?> readForRole(UserRole role) async =>
      _map[role];

  @override
  Future<void> save(SavedBiometricCredential credential) async =>
      _map[credential.role] = credential;
}

class _FakeSupportRepo implements SupportRepository {
  List<SupportTicket> tickets;
  String? lastReopenedId;
  String? lastReopenReason;

  _FakeSupportRepo(this.tickets);

  @override
  Future<List<SupportTicket>> listMyTickets() async => tickets;

  @override
  Future<SupportTicket> createTicket({
    String? orderId,
    required String subject,
    required String description,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {}

  @override
  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  }) async {
    lastReopenedId = ticketId;
    lastReopenReason = reason;
    final current = tickets.firstWhere((t) => t.id == ticketId);
    final reopened = SupportTicket(
      id: current.id,
      role: current.role,
      orderId: current.orderId,
      subject: current.subject,
      description: '${current.description}\n\n[Reopened] $reason',
      status: 'Open',
      resolutionNote: null,
      createdAtUtc: current.createdAtUtc,
    );
    tickets = tickets.map((t) => t.id == ticketId ? reopened : t).toList();
    return reopened;
  }
}

class _SilentReporter implements ClientErrorReporter {
  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

class _StubAuthRepo implements AuthRepository {
  _StubAuthRepo({this.failure});

  final AppFailure? failure;
  String? lastIdentifier;

  @override
  Future<LoginOutcome> login({
    required String identifier,
    required String password,
  }) async {
    lastIdentifier = identifier;
    if (failure != null) throw failure!;
    return LoginAuthenticated(
      AuthSession(
        userId: 'u-1',
        email: identifier,
        role: UserRole.customer,
        accessToken: 'jwt',
        refreshToken: 'ref',
        accessTokenExpiresAtUtc:
            DateTime.now().toUtc().add(const Duration(minutes: 15)),
      ),
    );
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _StubLegalRepo implements LegalRepository {
  @override
  Future<MyTermsStatus> getMyTermsStatus() async =>
      const MyTermsStatus(allAccepted: true, pending: [], accepted: []);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  setUp(() {
    SharedPreferences.setMockInitialValues(<String, Object>{});
  });

  test('ThemeModeController toggles and persists dark/light mode', () async {
    final controller = ThemeModeController();
    await controller.load();
    expect(controller.state, ThemeMode.light);

    await controller.setDarkMode(true);
    expect(controller.state, ThemeMode.dark);

    final reloaded = ThemeModeController();
    await reloaded.load();
    expect(reloaded.state, ThemeMode.dark);
  });

  test('NotificationRouteResolver routes support ticket & dispute alerts to /support',
      () {
    expect(
      NotificationRouteResolver.routeForTitle(
        'Support Ticket TKT-123 Resolved',
        UserRole.customer,
      ),
      '/support',
    );
    expect(
      NotificationRouteResolver.routeForTitle(
        'Order dispute updated',
        UserRole.tailor,
      ),
      '/support',
    );
  });

  testWidgets('SupportCenterPage opens ticket history sheet and reopens resolved dispute',
      (tester) async {
    final repo = _FakeSupportRepo([
      SupportTicket(
        id: 'TKT-900',
        role: 'Customer',
        orderId: 'ORD-42',
        subject: 'Hem uneven',
        description: 'The trouser hem needs fixing.',
        status: 'Resolved',
        resolutionNote: 'GeneralResolve: Tailor contacted.',
        createdAtUtc: DateTime.utc(2026, 12, 20),
      ),
    ]);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [supportRepositoryProvider.overrideWithValue(repo)],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const SupportCenterPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('support_ticket_TKT-900')));
    await tester.pumpAndSettle();

    expect(find.text('History & updates'), findsOneWidget);
    expect(find.text('Support resolution'), findsOneWidget);

    await tester.tap(find.byKey(const Key('support_reopen_toggle_button')));
    await tester.pumpAndSettle();

    await tester.enterText(
      find.byKey(const Key('support_reopen_reason_field')),
      'Tailor has not replied yet.',
    );
    await tester.tap(find.byKey(const Key('support_reopen_submit_button')));
    await tester.pumpAndSettle();

    expect(repo.lastReopenedId, 'TKT-900');
    expect(repo.lastReopenReason, 'Tailor has not replied yet.');
  });

  testWidgets('PromoBannerCarousel & CustomerFeatureIconGrid render cleanly',
      (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          promoBannersProvider.overrideWith((_) async => const [
                AppPopup(
                  popupId: 'POP-1',
                  name: 'Festive Promo',
                  title: 'Holiday Tailor Offers',
                  body: 'Save 15% on Agbada orders.',
                ),
              ]),
        ],
        child: MaterialApp(
          theme: AppTheme.dark,
          home: const Scaffold(
            body: Column(
              children: [
                PromoBannerCarousel(role: 'Customer'),
                CustomerFeatureIconGrid(includeMarketKeys: true),
              ],
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('promo_banner_carousel')), findsOneWidget);
    expect(find.text('Holiday Tailor Offers'), findsOneWidget);
    expect(find.byKey(const Key('market_find_tailor_button')), findsOneWidget);
    expect(find.byKey(const Key('market_drop_design_button')), findsOneWidget);
    expect(find.byKey(const Key('market_design_ideas_button')), findsOneWidget);
    expect(find.byKey(const Key('market_my_requests_button')), findsOneWidget);
  });

  testWidgets('LoginPage supports fingerprint sign-in and subtle role switch',
      (tester) async {
    final authRepo = _StubAuthRepo();
    final bioStore = _FakeBioStore([
      const SavedBiometricCredential(
        identifier: 'amaka@example.com',
        password: 'Password123!',
        role: UserRole.customer,
      ),
    ]);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(_StubLegalRepo()),
          biometricAuthenticatorProvider.overrideWithValue(_FakeBiometric()),
          biometricLoginStoreProvider.overrideWithValue(bioStore),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const LoginPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Subtle role switcher at bottom
    expect(find.byKey(const Key('login_subtle_role_switch')), findsOneWidget);
    await tester.ensureVisible(
      find.byKey(const Key('login_subtle_role_switch')),
    );
    await tester.tap(find.byKey(const Key('login_subtle_role_switch')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('login_role_option_tailor')));
    await tester.pumpAndSettle();
    expect(find.text('Tailor · Switch'), findsOneWidget);

    // Switch back to Customer and use Fingerprint Sign-In
    await tester.tap(find.byKey(const Key('login_subtle_role_switch')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('login_role_option_customer')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(
      find.byKey(const Key('login_fingerprint_button')),
    );
    await tester.tap(find.byKey(const Key('login_fingerprint_button')));
    await tester.pumpAndSettle();

    expect(authRepo.lastIdentifier, 'amaka@example.com');
  });

  for (final (failure, kept) in <(AppFailure, bool)>[
    (const NetworkFailure(), true),
    (const UnauthorizedFailure('Wrong email or password.'), false),
  ]) {
    testWidgets(
        'a ${failure.runtimeType} at fingerprint sign-in '
        '${kept ? 'keeps' : 'forgets'} the saved details', (tester) async {
      final bioStore = _FakeBioStore([
        const SavedBiometricCredential(
          identifier: 'amaka@example.com',
          password: 'Password123!',
          role: UserRole.customer,
        ),
      ]);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider
                .overrideWithValue(_StubAuthRepo(failure: failure)),
            legalRepositoryProvider.overrideWithValue(_StubLegalRepo()),
            clientErrorReporterProvider.overrideWithValue(_SilentReporter()),
            biometricAuthenticatorProvider.overrideWithValue(_FakeBiometric()),
            biometricLoginStoreProvider.overrideWithValue(bioStore),
          ],
          child: MaterialApp(theme: AppTheme.light, home: const LoginPage()),
        ),
      );
      await tester.pumpAndSettle();
      final button = find.byKey(const Key('login_fingerprint_button'));
      await tester.ensureVisible(button);
      await tester.tap(button);
      await tester.pumpAndSettle();

      expect(await bioStore.readForRole(UserRole.customer) != null, kept);
    });
  }
}
