import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/customer_kyc.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/domain/repositories/compliance_repository.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/pages/customer_kyc_page.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';

class _FakeComplianceRepository implements ComplianceRepository {
  CustomerKyc? kyc;
  Object? getError;
  bool uploadedBytes = false;
  bool submitted = false;

  _FakeComplianceRepository({this.kyc, this.getError});

  @override
  Future<CustomerKyc?> getMyKyc() async {
    if (getError != null) throw getError!;
    return kyc;
  }

  @override
  Future<CustomerKyc> saveMyKyc({
    required CustomerIdType idType,
    required String idNumber,
  }) async {
    final now = DateTime.utc(2026, 12, 19);
    final masked = idNumber.length <= 4
        ? '****'
        : '${'*' * (idNumber.length - 4)}${idNumber.substring(idNumber.length - 4)}';
    kyc = CustomerKyc(
      kycId: kyc?.kycId ?? 'CKY-001',
      userId: 'USR-1',
      idType: idType,
      maskedIdNumber: masked,
      status: CustomerKycStatus.draft,
      rejectionReason: null,
      documents: kyc?.documents ?? const [],
      missingDocuments: kyc?.documents.any(
                (d) => d.type == CustomerKycDocumentType.idDocument,
              ) ==
              true
          ? const []
          : const [CustomerKycDocumentType.idDocument],
      submittedAtUtc: null,
      reviewedAtUtc: null,
      createdAtUtc: now,
      updatedAtUtc: now,
    );
    return kyc!;
  }

  @override
  Future<CustomerKycUploadTicket> requestMyKycDocumentUpload({
    required CustomerKycDocumentType type,
    required String contentType,
  }) async {
    final now = DateTime.utc(2026, 12, 19);
    final doc = CustomerKycDocument(
      documentId: 'CKD-${type.apiValue}',
      type: type,
      contentType: contentType,
      uploadedAtUtc: now,
    );
    final nextDocs = [...(kyc?.documents ?? const <CustomerKycDocument>[]), doc];
    kyc = CustomerKyc(
      kycId: kyc!.kycId,
      userId: kyc!.userId,
      idType: kyc!.idType,
      maskedIdNumber: kyc!.maskedIdNumber,
      status: kyc!.status,
      rejectionReason: kyc!.rejectionReason,
      documents: nextDocs,
      missingDocuments: nextDocs.any(
        (d) => d.type == CustomerKycDocumentType.idDocument,
      )
          ? const []
          : const [CustomerKycDocumentType.idDocument],
      submittedAtUtc: kyc!.submittedAtUtc,
      reviewedAtUtc: kyc!.reviewedAtUtc,
      createdAtUtc: kyc!.createdAtUtc,
      updatedAtUtc: now,
    );
    return CustomerKycUploadTicket(
      documentId: doc.documentId,
      type: type,
      uploadUrl: 'https://r2.test/put/${doc.documentId}',
      expiresAtUtc: now.add(const Duration(minutes: 15)),
    );
  }

  @override
  Future<void> uploadBytesToPresignedUrl({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    uploadedBytes = true;
  }

  @override
  Future<void> deleteMyKycDocument(String documentId) async {
    final nextDocs =
        kyc!.documents.where((d) => d.documentId != documentId).toList();
    kyc = CustomerKyc(
      kycId: kyc!.kycId,
      userId: kyc!.userId,
      idType: kyc!.idType,
      maskedIdNumber: kyc!.maskedIdNumber,
      status: kyc!.status,
      rejectionReason: kyc!.rejectionReason,
      documents: nextDocs,
      missingDocuments: nextDocs.any(
        (d) => d.type == CustomerKycDocumentType.idDocument,
      )
          ? const []
          : const [CustomerKycDocumentType.idDocument],
      submittedAtUtc: kyc!.submittedAtUtc,
      reviewedAtUtc: kyc!.reviewedAtUtc,
      createdAtUtc: kyc!.createdAtUtc,
      updatedAtUtc: DateTime.utc(2026, 12, 19),
    );
  }

  @override
  Future<CustomerKyc> submitMyKyc() async {
    submitted = true;
    kyc = CustomerKyc(
      kycId: kyc!.kycId,
      userId: kyc!.userId,
      idType: kyc!.idType,
      maskedIdNumber: kyc!.maskedIdNumber,
      status: CustomerKycStatus.pending,
      rejectionReason: null,
      documents: kyc!.documents,
      missingDocuments: const [],
      submittedAtUtc: DateTime.utc(2026, 12, 19),
      reviewedAtUtc: null,
      createdAtUtc: kyc!.createdAtUtc,
      updatedAtUtc: DateTime.utc(2026, 12, 19),
    );
    return kyc!;
  }

  @override
  Future<DueDiligenceStatus> getMyStatus() => throw UnimplementedError();

  @override
  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin) =>
      throw UnimplementedError();

  @override
  Future<Guarantor> addGuarantor(GuarantorInput input) =>
      throw UnimplementedError();

  @override
  Future<Guarantor> updateGuarantor(String guarantorId, GuarantorInput input) =>
      throw UnimplementedError();

  @override
  Future<void> deleteGuarantor(String guarantorId) =>
      throw UnimplementedError();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  Widget wrap(_FakeComplianceRepository repo, {KycFilePicker? picker}) {
    return ProviderScope(
      overrides: [complianceRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp(home: CustomerKycPage(filePicker: picker)),
    );
  }

  testWidgets('not started -> save details -> upload ID -> submit moves to Under review',
      (tester) async {
    final repo = _FakeComplianceRepository();
    await tester.pumpWidget(
      wrap(
        repo,
        picker: (_) async => PickedKycFile(
          bytes: Uint8List.fromList([1, 2, 3, 4]),
          contentType: 'image/jpeg',
          fileName: 'nin.jpg',
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Not started'), findsOneWidget);

    await tester.enterText(
      find.byKey(const Key('kyc_id_number_field')),
      '12345678901',
    );
    await tester.tap(find.byKey(const Key('kyc_save_details_button')));
    await tester.pumpAndSettle();

    expect(find.text('Draft'), findsOneWidget);
    expect(find.text('Saved ID number: *******8901'), findsOneWidget);

    await tester.ensureVisible(find.byKey(const Key('kyc_upload_IdDocument')));
    await tester.tap(find.byKey(const Key('kyc_upload_IdDocument')));
    await tester.pumpAndSettle();

    expect(repo.uploadedBytes, isTrue);
    expect(find.text('Uploaded (image/jpeg)'), findsOneWidget);

    await tester.pump(const Duration(seconds: 5));
    await tester.pumpAndSettle();
    await tester.drag(find.byType(SingleChildScrollView), const Offset(0, -300));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('kyc_submit_button')));
    await tester.pumpAndSettle();

    expect(repo.submitted, isTrue);
    expect(find.text('Under review'), findsOneWidget);
  });

  testWidgets('shows rejection reason and Resubmit CTA for Rejected status',
      (tester) async {
    final now = DateTime.utc(2026, 12, 19);
    final repo = _FakeComplianceRepository(
      kyc: CustomerKyc(
        kycId: 'CKY-2',
        userId: 'USR-1',
        idType: CustomerIdType.passport,
        maskedIdNumber: '*****6789',
        status: CustomerKycStatus.rejected,
        rejectionReason: 'Document photo is blurry.',
        documents: [
          CustomerKycDocument(
            documentId: 'CKD-1',
            type: CustomerKycDocumentType.idDocument,
            contentType: 'image/png',
            uploadedAtUtc: now,
          ),
        ],
        missingDocuments: const [],
        submittedAtUtc: now,
        reviewedAtUtc: now,
        createdAtUtc: now,
        updatedAtUtc: now,
      ),
    );

    await tester.pumpWidget(wrap(repo));
    await tester.pumpAndSettle();

    expect(find.text('Needs changes'), findsOneWidget);
    expect(find.textContaining('Document photo is blurry.'), findsOneWidget);
    expect(find.text('Resubmit for review'), findsOneWidget);
  });

  testWidgets('shows Verified banner and hides submit button when Verified',
      (tester) async {
    final now = DateTime.utc(2026, 12, 19);
    final repo = _FakeComplianceRepository(
      kyc: CustomerKyc(
        kycId: 'CKY-3',
        userId: 'USR-1',
        idType: CustomerIdType.nin,
        maskedIdNumber: '*******8901',
        status: CustomerKycStatus.verified,
        rejectionReason: null,
        documents: const [],
        missingDocuments: const [],
        submittedAtUtc: now,
        reviewedAtUtc: now,
        createdAtUtc: now,
        updatedAtUtc: now,
      ),
    );

    await tester.pumpWidget(wrap(repo));
    await tester.pumpAndSettle();

    expect(find.text('Verified'), findsOneWidget);
    expect(find.byKey(const Key('kyc_submit_button')), findsNothing);
  });

  testWidgets('shows retry error state when offline', (tester) async {
    final repo = _FakeComplianceRepository(
      getError: const NetworkFailure('No internet connection.'),
    );

    await tester.pumpWidget(wrap(repo));
    await tester.pumpAndSettle();

    expect(find.textContaining('No internet connection.'), findsOneWidget);
  });
}
