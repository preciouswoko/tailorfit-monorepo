import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/domain/repositories/auth_repository.dart';
import 'package:tailorfit_mobile/features/auth/presentation/pages/login_page.dart';
import 'package:tailorfit_mobile/features/auth/presentation/pages/register_page.dart';
import 'package:tailorfit_mobile/features/auth/presentation/pages/verify_login_page.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/legal/domain/entities/legal_document.dart';
import 'package:tailorfit_mobile/features/legal/domain/repositories/legal_repository.dart';
import 'package:tailorfit_mobile/features/legal/presentation/pages/terms_reaccept_page.dart';
import 'package:tailorfit_mobile/features/legal/presentation/state/legal_provider.dart';

class _FakeAuthRepository implements AuthRepository {
  bool returnChallenge = false;
  UserRole loginRole = UserRole.customer;
  bool loggedOut = false;
  List<TermsReference>? lastRegisteredTerms;
  String? lastVerifiedCode;

  AuthSession _fakeSession(UserRole role) => AuthSession(
        userId: 'u-1',
        email: 'amaka@example.com',
        role: role,
        accessToken: 'jwt',
        refreshToken: 'ref',
        accessTokenExpiresAtUtc:
            DateTime.now().toUtc().add(const Duration(minutes: 15)),
      );

  @override
  Future<AuthSession?> restoreSession() async => null;

  @override
  Future<LoginOutcome> login({
    required String identifier,
    required String password,
  }) async {
    if (returnChallenge) {
      return LoginVerificationRequired(
        LoginChallenge(
          challengeId: 'ch-123',
          sentTo: 'a***@example.com',
          expiresAtUtc: DateTime.now().toUtc().add(const Duration(minutes: 10)),
        ),
      );
    }
    return LoginAuthenticated(_fakeSession(loginRole));
  }

  @override
  Future<AuthSession> verifyLogin({
    required String challengeId,
    required String code,
  }) async {
    lastVerifiedCode = code;
    return _fakeSession(loginRole);
  }

  Gender? lastRegisteredGender;

  @override
  Future<AuthSession> register({
    required String email,
    required String password,
    required String fullName,
    required UserRole role,
    required List<TermsReference> acceptedTerms,
    String? phoneNumber,
    Gender? gender,
  }) async {
    lastRegisteredTerms = acceptedTerms;
    lastRegisteredGender = gender;
    return _fakeSession(role);
  }

  @override
  Future<AuthSession> refreshSession(String refreshToken) async =>
      _fakeSession(loginRole);

  @override
  Future<void> logout() async {
    loggedOut = true;
  }

  @override
  Future<void> requestPasswordReset(String email) async {}

  @override
  Future<void> confirmPasswordReset({
    required String token,
    required String newPassword,
  }) async {}
}

class _FakeLegalRepository implements LegalRepository {
  List<TermsReference>? lastAccepted;
  bool allAccepted;
  final bool withFabricAgreement;

  _FakeLegalRepository({
    this.allAccepted = false,
    this.withFabricAgreement = false,
  });

  static final _fabricAgreement = LegalDocument(
    id: 'd-3',
    kind: LegalDocument.fabricLiabilityKind,
    version: '2026-12-10',
    title: 'Fabric Care and Liability Agreement',
    body: 'You pay for fabric damaged through your fault.',
    publishedAtUtc: DateTime.utc(2026, 12, 10),
    isPlaceholder: false,
  );

  List<LegalDocument> get _all =>
      withFabricAgreement ? [..._docs, _fabricAgreement] : _docs;

  static final _docs = [
    LegalDocument(
      id: 'd-1',
      kind: 'TermsOfService',
      version: '2026-01',
      title: 'Terms of Service',
      body: 'Full terms body text.',
      publishedAtUtc: DateTime.utc(2026, 1, 1),
      isPlaceholder: false,
    ),
    LegalDocument(
      id: 'd-2',
      kind: 'PrivacyPolicy',
      version: '2026-01',
      title: 'Privacy Policy',
      body: 'Full privacy policy text.',
      publishedAtUtc: DateTime.utc(2026, 1, 1),
      isPlaceholder: false,
    ),
  ];

  @override
  Future<List<LegalDocument>> getCurrentDocuments({String? role}) async =>
      _all;

  @override
  Future<MyTermsStatus> getMyTermsStatus() async => MyTermsStatus(
        allAccepted: allAccepted,
        pending: allAccepted ? const [] : _all,
        accepted: const [],
      );

  @override
  Future<MyTermsStatus> acceptTerms(List<TermsReference> accepted) async {
    lastAccepted = accepted;
    return const MyTermsStatus(allAccepted: true, pending: [], accepted: []);
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('LoginPage triggers 202 challenge state on new device',
      (tester) async {
    final authRepo = _FakeAuthRepository()..returnChallenge = true;
    late ProviderContainer container;

    final router = GoRouter(
      initialLocation: '/login',
      routes: [
        GoRoute(path: '/login', builder: (_, __) => const LoginPage()),
        GoRoute(path: '/register', builder: (_, __) => const RegisterPage()),
      ],
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [authRepositoryProvider.overrideWithValue(authRepo)],
        child: Consumer(
          builder: (context, ref, _) {
            container = ProviderScope.containerOf(context);
            return MaterialApp.router(routerConfig: router);
          },
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.enterText(
        find.byType(TextFormField).at(0), 'amaka@example.com');
    await tester.enterText(find.byType(TextFormField).at(1), 'Password123!');
    await tester.tap(find.text('Sign In'));
    await tester.pumpAndSettle();

    expect(
      container.read(authControllerProvider).status,
      AuthStatus.challengeRequired,
    );
  });

  testWidgets('VerifyLoginPage validates and submits 6-digit code',
      (tester) async {
    final authRepo = _FakeAuthRepository()..returnChallenge = true;
    final legalRepo = _FakeLegalRepository(allAccepted: true);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: VerifyLoginPage()),
      ),
    );
    await tester.pumpAndSettle();

    final container = ProviderScope.containerOf(
      tester.element(find.byType(VerifyLoginPage)),
    );
    await container
        .read(authControllerProvider.notifier)
        .login(identifier: 'amaka@example.com', password: 'Password123!');
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextFormField), '482910');
    await tester.tap(find.text('Verify and Sign In'));
    await tester.pumpAndSettle();

    expect(authRepo.lastVerifiedCode, '482910');
    expect(container.read(authControllerProvider).status,
        AuthStatus.authenticated);
  });

  testWidgets('LoginPage signs out Admin and tells them to use admin portal',
      (tester) async {
    final authRepo = _FakeAuthRepository()..loginRole = UserRole.admin;
    final legalRepo = _FakeLegalRepository(allAccepted: true);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: LoginPage()),
      ),
    );
    await tester.pumpAndSettle();

    await tester.enterText(
        find.byType(TextFormField).at(0), 'admin@tailorfit.ng');
    await tester.enterText(find.byType(TextFormField).at(1), 'Password123!');
    await tester.tap(find.text('Sign In'));
    await tester.pumpAndSettle();

    expect(authRepo.loggedOut, isTrue);
    expect(find.textContaining('Use the TailorFit admin portal'), findsOneWidget);
  });

  testWidgets('LoginPage transitions to termsRequired when pending terms exist',
      (tester) async {
    final authRepo = _FakeAuthRepository();
    final legalRepo = _FakeLegalRepository(allAccepted: false);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: LoginPage()),
      ),
    );
    await tester.pumpAndSettle();

    final container = ProviderScope.containerOf(
      tester.element(find.byType(LoginPage)),
    );
    await tester.enterText(
        find.byType(TextFormField).at(0), 'amaka@example.com');
    await tester.enterText(find.byType(TextFormField).at(1), 'Password123!');
    await tester.tap(find.text('Sign In'));
    await tester.pumpAndSettle();

    expect(
      container.read(authControllerProvider).status,
      AuthStatus.termsRequired,
    );
  });

  testWidgets(
      'RegisterPage loads legal docs, requires checkbox, and submits acceptedTerms',
      (tester) async {
    final authRepo = _FakeAuthRepository();
    final legalRepo = _FakeLegalRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: RegisterPage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Terms of Service (v2026-01)'), findsOneWidget);
    expect(find.text('Privacy Policy (v2026-01)'), findsOneWidget);

    await tester.enterText(find.byType(TextFormField).at(0), 'Amaka Okafor');
    await tester.enterText(
        find.byType(TextFormField).at(1), 'amaka@example.com');
    await tester.enterText(find.byType(TextFormField).at(3), 'Password123!');

    await tester.ensureVisible(find.text('Create Account'));
    await tester.tap(find.text('Create Account'));
    await tester.pumpAndSettle();
    expect(find.text('Choose male or female.'), findsOneWidget);
    await tester.ensureVisible(find.byKey(const Key('gender_Female')));
    await tester.tap(find.byKey(const Key('gender_Female')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.text('Create Account'));
    await tester.tap(find.text('Create Account'));
    await tester.pumpAndSettle();
    expect(
      find.text('Please accept the current legal documents to continue.'),
      findsOneWidget,
    );

    await tester.ensureVisible(find.byType(Checkbox));
    await tester.tap(find.byType(Checkbox));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.text('Create Account'));
    await tester.tap(find.text('Create Account'));
    await tester.pumpAndSettle();

    expect(authRepo.lastRegisteredTerms, hasLength(2));
    expect(authRepo.lastRegisteredTerms!.first.kind, 'TermsOfService');
    expect(authRepo.lastRegisteredGender, Gender.female);
  });

  testWidgets('TermsReacceptPage loads pending docs and posts acceptance',
      (tester) async {
    final authRepo = _FakeAuthRepository();
    final legalRepo = _FakeLegalRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: TermsReacceptPage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Terms of Service'), findsOneWidget);
    await tester.tap(find.byType(Checkbox));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Accept and Continue'));
    await tester.pumpAndSettle();

    expect(legalRepo.lastAccepted, hasLength(2));
  });

  testWidgets(
      'TermsReacceptPage needs the separate fabric "I accept" before continuing',
      (tester) async {
    final authRepo = _FakeAuthRepository();
    final legalRepo = _FakeLegalRepository(withFabricAgreement: true);
    // A tall screen, so the lazy list builds every row down to the button.
    tester.view.physicalSize = const Size(1080, 4000);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authRepositoryProvider.overrideWithValue(authRepo),
          legalRepositoryProvider.overrideWithValue(legalRepo),
        ],
        child: const MaterialApp(home: TermsReacceptPage()),
      ),
    );
    await tester.pumpAndSettle();

    final fabricBox = find.byKey(const Key('fabric-liability-accept'));
    expect(fabricBox, findsOneWidget);
    expect(find.textContaining('I will pay for it'), findsOneWidget);

    // The general checkbox alone is not enough.
    await tester.tap(find.byType(Checkbox).first);
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.text('Accept and Continue'));
    await tester.tap(find.text('Accept and Continue'));
    await tester.pumpAndSettle();
    expect(legalRepo.lastAccepted, isNull);

    await tester.ensureVisible(fabricBox);
    await tester.tap(fabricBox);
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.text('Accept and Continue'));
    await tester.tap(find.text('Accept and Continue'));
    await tester.pumpAndSettle();

    expect(legalRepo.lastAccepted, hasLength(3));
    expect(
      legalRepo.lastAccepted!.map((t) => t.kind),
      contains(LegalDocument.fabricLiabilityKind),
    );
  });
}
