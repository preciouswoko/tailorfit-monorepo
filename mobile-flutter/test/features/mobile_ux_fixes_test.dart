import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/network/dio_error_mapper.dart';
import 'package:tailorfit_mobile/core/utils/validators.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/domain/repositories/compliance_repository.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';
import 'package:tailorfit_mobile/shared/widgets/phone_number_field.dart';
import 'package:tailorfit_mobile/shared/widgets/profile_security_section.dart';
import 'package:tailorfit_mobile/shared/widgets/state_views.dart';

class _StubComplianceRepository implements ComplianceRepository {
  final DueDiligenceStatus status;
  _StubComplianceRepository(this.status);

  @override
  Future<DueDiligenceStatus> getMyStatus() async => status;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  test('splitPhoneNumber keeps the country apart from what people type', () {
    final nigerian = splitPhoneNumber('+2348031234567');
    expect(nigerian.country.isoCode, 'NG');
    expect(nigerian.local, '8031234567');
    expect(splitPhoneNumber('+447700900077').country.isoCode, 'GB');

    // Typed the local way before the app had a country picker.
    expect(splitPhoneNumber('08031234567').country.isoCode, 'NG');
    expect(splitPhoneNumber('08031234567').local, '08031234567');

    // A country that isn't in the list keeps its whole number.
    final portuguese = splitPhoneNumber('+351912345678');
    expect(
      Validators.combineCountryAndPhone(
        portuguese.country.dialCode,
        portuguese.local,
      ),
      '+351912345678',
    );
    expect(splitPhoneNumber(null).local, isEmpty);
  });

  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('DioErrorMapper.mapUpload', () {
    test('never maps R2 401/403 storage errors to session expired', () {
      final err401 = DioException(
        requestOptions: RequestOptions(path: 'https://acct.r2.cloudflarestorage.com/b/k'),
        response: Response(
          requestOptions: RequestOptions(path: '/'),
          statusCode: 401,
          data: '<Error><Code>Unauthorized</Code></Error>',
        ),
        type: DioExceptionType.badResponse,
      );

      final failure = DioErrorMapper.mapUpload(err401);
      expect(failure, isA<ServerFailure>());
      expect(failure, isNot(isA<UnauthorizedFailure>()));
      expect(failure.message.toLowerCase(), isNot(contains('session')));
    });
  });

  group('Validators.combineCountryAndPhone', () {
    test('strips leading zero and prepends selected country dial code', () {
      expect(
        Validators.combineCountryAndPhone('+234', '07068929971'),
        '+2347068929971',
      );
      expect(
        Validators.combineCountryAndPhone('+234', '801 234 5678'),
        '+2348012345678',
      );
      expect(
        Validators.combineCountryAndPhone('+44', '07700 900077'),
        '+447700900077',
      );
      expect(
        Validators.combineCountryAndPhone('+234', '+447700900077'),
        '+447700900077',
      );
      expect(
        Validators.optionalLocalPhone('+234', '07068929971'),
        isNull,
      );
    });
  });

  group('ProfileSecuritySection role gating', () {
    testWidgets('hides Guarantors row for Customer accounts', (tester) async {
      final repo = _StubComplianceRepository(
        const DueDiligenceStatus(
          userId: 'c-1',
          role: 'Customer',
          level: DueDiligenceLevel.none,
          missing: ['Add your next of kin.'],
          nextOfKin: null,
          guarantors: [],
          guarantorsRequired: 0,
          canRiderGoOnline: false,
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const Scaffold(body: ProfileSecuritySection()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Next of Kin'), findsOneWidget);
      expect(find.text('Guarantors'), findsNothing);
    });

    testWidgets('shows Guarantors row for Tailor and Rider accounts',
        (tester) async {
      for (final role in ['Tailor', 'Rider']) {
        final repo = _StubComplianceRepository(
          DueDiligenceStatus(
            userId: 'u-$role',
            role: role,
            level: DueDiligenceLevel.basic,
            missing: const ['Submit 2 guarantors.'],
            nextOfKin: null,
            guarantors: const [],
            guarantorsRequired: 2,
            canRiderGoOnline: false,
          ),
        );

        await tester.pumpWidget(
          ProviderScope(
            overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
            child: MaterialApp(
              theme: AppTheme.light,
              home: const Scaffold(body: ProfileSecuritySection()),
            ),
          ),
        );
        await tester.pumpAndSettle();

        expect(find.text('Guarantors'), findsOneWidget);
      }
    });
  });

  group('PhoneNumberField & EmptyStateView', () {
    testWidgets('PhoneNumberField lets user pick a different country code',
        (tester) async {
      final controller = TextEditingController();
      CountryDialOption selected = kCountryDialOptions.first;

      await tester.pumpWidget(
        MaterialApp(
          theme: AppTheme.light,
          home: Scaffold(
            body: StatefulBuilder(
              builder: (context, setState) => Padding(
                padding: const EdgeInsets.all(16),
                child: PhoneNumberField(
                  controller: controller,
                  selectedCountry: selected,
                  onCountryChanged: (next) => setState(() => selected = next),
                ),
              ),
            ),
          ),
        ),
      );

      expect(find.text('+234'), findsOneWidget);
      await tester.tap(find.byKey(const Key('country_code_picker_button')));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('country_code_search_field')),
        'United Kingdom',
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('country_option_GB')));
      await tester.pumpAndSettle();

      expect(selected.isoCode, 'GB');
      expect(find.text('+44'), findsOneWidget);
    });

    testWidgets('EmptyStateView renders long CTA label without overflow',
        (tester) async {
      await tester.pumpWidget(
        MaterialApp(
          theme: AppTheme.light,
          home: Scaffold(
            body: EmptyStateView(
              icon: Icons.straighten,
              title: 'No measurements saved yet',
              message: 'Enter measurements manually.',
              actionLabel: 'Enter Measurements Manually',
              onAction: () {},
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Enter Measurements Manually'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  });
}
