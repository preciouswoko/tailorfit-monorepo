import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/scan_privacy_controls_card.dart';
import 'package:tailorfit_mobile/features/privacy/domain/entities/privacy_consent.dart';
import 'package:tailorfit_mobile/features/privacy/domain/repositories/privacy_repository.dart';
import 'package:tailorfit_mobile/features/privacy/presentation/pages/privacy_page.dart';
import 'package:tailorfit_mobile/features/privacy/presentation/state/privacy_provider.dart';

class _AuthedAuthController extends AuthController {
  _AuthedAuthController(this.role);

  final UserRole role;

  @override
  AuthState build() {
    return AuthState(
      status: AuthStatus.authenticated,
      session: AuthSession(
        userId: 'u-1',
        email: '${role.apiValue.toLowerCase()}@tailorfit.test',
        role: role,
        accessToken: 'token',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: DateTime.utc(2030),
      ),
    );
  }
}

class _FakePrivacyRepository implements PrivacyRepository {
  _FakePrivacyRepository(this.consents);

  List<PrivacyConsent> consents;
  String? withdrawnPurpose;

  @override
  Future<List<PrivacyConsent>> getConsents() async => consents;

  @override
  Future<void> withdrawConsent(String purpose) async {
    withdrawnPurpose = purpose;
    consents = [
      for (final consent in consents)
        if (consent.purpose != purpose) consent,
    ];
  }
}

Future<void> _pumpPrivacyPage(
  WidgetTester tester, {
  required UserRole role,
  required _FakePrivacyRepository repository,
}) async {
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        authControllerProvider.overrideWith(() => _AuthedAuthController(role)),
        privacyRepositoryProvider.overrideWithValue(repository),
        hasBodyScanConsentProvider.overrideWith((ref) async => false),
      ],
      child: const MaterialApp(home: PrivacyPage()),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('a tailor sees consents and data rights but no scan card',
      (tester) async {
    await _pumpPrivacyPage(
      tester,
      role: UserRole.tailor,
      repository: _FakePrivacyRepository([]),
    );

    expect(find.byType(ScanPrivacyControlsCard), findsNothing);
    expect(find.text('Body Scan Processing'), findsOneWidget);
    expect(find.text('Not granted'), findsOneWidget);
    expect(find.text('Export my data'), findsOneWidget);
    expect(find.text('Delete my account'), findsOneWidget);
    expect(find.textContaining('Coming soon'), findsOneWidget);
    expect(find.byKey(const Key('delete_account_tile')), findsOneWidget);
  });

  testWidgets('a customer sees the existing scan privacy card', (tester) async {
    await _pumpPrivacyPage(
      tester,
      role: UserRole.customer,
      repository: _FakePrivacyRepository([]),
    );

    expect(find.byType(ScanPrivacyControlsCard), findsOneWidget);
  });

  testWidgets('withdrawing body scan consent confirms and calls the API',
      (tester) async {
    final repository = _FakePrivacyRepository([
      PrivacyConsent(
        purpose: PrivacyPurposes.bodyScanProcessing,
        policyVersion: '2026-12-03',
        grantedAtUtc: DateTime.utc(2026, 12, 3),
      ),
    ]);

    await _pumpPrivacyPage(
      tester,
      role: UserRole.customer,
      repository: repository,
    );

    expect(find.textContaining('policy 2026-12-03'), findsOneWidget);

    await tester.tap(
      find.byKey(const Key('withdraw_BodyScanProcessing')),
    );
    await tester.pumpAndSettle();
    expect(find.text('Withdraw Body Scan Processing consent?'), findsOneWidget);

    await tester.tap(find.byKey(const Key('confirm_withdraw_consent')));
    await tester.pumpAndSettle();

    expect(repository.withdrawnPurpose, PrivacyPurposes.bodyScanProcessing);
    expect(find.text('Consent withdrawn.'), findsOneWidget);
  });
}
