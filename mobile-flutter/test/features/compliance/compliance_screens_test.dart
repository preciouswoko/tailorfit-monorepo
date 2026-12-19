import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/customer_kyc.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/domain/repositories/compliance_repository.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/pages/guarantor_form_page.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/pages/guarantors_page.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/pages/next_of_kin_page.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';

class _FakeComplianceRepository implements ComplianceRepository {
  DueDiligenceStatus status;
  ValidationFailure? nextOfKinError;
  ValidationFailure? guarantorError;
  NextOfKin? savedNextOfKin;
  GuarantorInput? addedGuarantor;

  _FakeComplianceRepository(this.status);

  @override
  Future<DueDiligenceStatus> getMyStatus() async => status;

  @override
  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin) async {
    if (nextOfKinError != null) throw nextOfKinError!;
    savedNextOfKin = nextOfKin;
    return status;
  }

  @override
  Future<Guarantor> addGuarantor(GuarantorInput input) async {
    if (guarantorError != null) throw guarantorError!;
    addedGuarantor = input;
    return Guarantor(
      id: 'g-new',
      fullName: input.fullName,
      phoneNumber: input.phoneNumber,
      address: input.address,
      occupation: input.occupation,
      relationship: input.relationship,
      idType: input.idType,
      idNumber: '****1234',
      status: GuarantorStatus.pending,
      createdAtUtc: DateTime.utc(2026, 12, 6),
    );
  }

  @override
  Future<Guarantor> updateGuarantor(
    String guarantorId,
    GuarantorInput input,
  ) =>
      addGuarantor(input);

  @override
  Future<void> deleteGuarantor(String guarantorId) async {}

  @override
  Future<CustomerKyc?> getMyKyc() async => null;

  @override
  Future<CustomerKyc> saveMyKyc({
    required CustomerIdType idType,
    required String idNumber,
  }) =>
      throw UnimplementedError();

  @override
  Future<CustomerKycUploadTicket> requestMyKycDocumentUpload({
    required CustomerKycDocumentType type,
    required String contentType,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> uploadBytesToPresignedUrl({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {}

  @override
  Future<void> deleteMyKycDocument(String documentId) async {}

  @override
  Future<CustomerKyc> submitMyKyc() => throw UnimplementedError();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'NextOfKinPage displays API validation error on phoneNumber field',
      (tester) async {
    final repo = _FakeComplianceRepository(
      const DueDiligenceStatus(
        userId: 'u-1',
        role: 'Customer',
        level: DueDiligenceLevel.none,
        missing: ['Next of kin'],
        nextOfKin: null,
        guarantors: [],
        guarantorsRequired: 0,
        canRiderGoOnline: false,
      ),
    )..nextOfKinError = const ValidationFailure(
        'phoneNumber must include the country code',
        fieldErrors: {
          'phoneNumber': 'phoneNumber must include the country code',
        },
      );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: NextOfKinPage()),
      ),
    );
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextFormField).at(0), 'Chinedu Okafor');
    await tester.enterText(find.byType(TextFormField).at(1), 'Brother');
    await tester.enterText(find.byType(TextFormField).at(2), '+2348012345678');
    await tester.enterText(
        find.byType(TextFormField).at(3), '14 Admiralty Way');

    await tester.ensureVisible(find.text('Save Next of Kin'));
    await tester.tap(find.text('Save Next of Kin'));
    await tester.pumpAndSettle();

    expect(
      find.text('phoneNumber must include the country code'),
      findsOneWidget,
    );
  });

  testWidgets(
      'GuarantorsPage shows Rider banner, Rejected reason, and locks Verified guarantor',
      (tester) async {
    final repo = _FakeComplianceRepository(
      DueDiligenceStatus(
        userId: 'r-1',
        role: 'Rider',
        level: DueDiligenceLevel.basic,
        missing: ['2 guarantors'],
        nextOfKin: null,
        guarantors: [
          Guarantor(
            id: 'g-1',
            fullName: 'Ada Obi',
            phoneNumber: '+2348011111111',
            address: '10 Marina',
            occupation: 'Teacher',
            relationship: 'Aunt',
            idType: GuarantorIdType.nin,
            idNumber: '****1111',
            status: GuarantorStatus.verified,
            createdAtUtc: DateTime.utc(2026, 12, 1),
          ),
          Guarantor(
            id: 'g-2',
            fullName: 'Musa Bello',
            phoneNumber: '+2348022222222',
            address: '5 Broad St',
            occupation: 'Trader',
            relationship: 'Friend',
            idType: GuarantorIdType.passport,
            idNumber: '****2222',
            status: GuarantorStatus.rejected,
            rejectionReason: 'ID photo did not match',
            createdAtUtc: DateTime.utc(2026, 12, 2),
          ),
        ],
        guarantorsRequired: 2,
        canRiderGoOnline: false,
      ),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: GuarantorsPage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.text('Guarantor verification required to go online'),
      findsOneWidget,
    );
    expect(find.text('Verified'), findsOneWidget);
    expect(find.text('Rejected'), findsOneWidget);
    expect(
      find.text('Rejection reason: ID photo did not match'),
      findsOneWidget,
    );
    // Only the Rejected guarantor has Edit/Remove; Verified is locked.
    expect(find.text('Edit'), findsOneWidget);
    expect(find.text('Remove'), findsOneWidget);
    expect(find.text('Add Guarantor'), findsNothing);
  });

  testWidgets('GuarantorFormPage submits valid guarantor details',
      (tester) async {
    final repo = _FakeComplianceRepository(
      const DueDiligenceStatus(
        userId: 'r-1',
        role: 'Rider',
        level: DueDiligenceLevel.basic,
        missing: [],
        nextOfKin: null,
        guarantors: [],
        guarantorsRequired: 2,
        canRiderGoOnline: false,
      ),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: GuarantorFormPage()),
      ),
    );
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextFormField).at(0), 'Tunde Adeyemi');
    await tester.enterText(find.byType(TextFormField).at(1), '+2348099999999');
    await tester.enterText(find.byType(TextFormField).at(3), 'Uncle');
    await tester.enterText(find.byType(TextFormField).at(4), 'Engineer');
    await tester.enterText(find.byType(TextFormField).at(5), '22 Allen Ave');
    await tester.enterText(find.byType(TextFormField).at(6), '12345678901');

    await tester.ensureVisible(find.text('Submit Guarantor'));
    await tester.tap(find.text('Submit Guarantor'));
    await tester.pumpAndSettle();

    expect(repo.addedGuarantor?.fullName, 'Tunde Adeyemi');
    expect(repo.addedGuarantor?.idType, GuarantorIdType.nin);
  });
}
