import 'dart:typed_data';

import '../entities/customer_kyc.dart';
import '../entities/due_diligence.dart';

abstract interface class ComplianceRepository {
  Future<DueDiligenceStatus> getMyStatus();

  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin);

  Future<Guarantor> addGuarantor(GuarantorInput input);

  Future<Guarantor> updateGuarantor(String guarantorId, GuarantorInput input);

  Future<void> deleteGuarantor(String guarantorId);

  Future<CustomerKyc?> getMyKyc();

  Future<CustomerKyc> saveMyKyc({
    required CustomerIdType idType,
    required String idNumber,
  });

  Future<CustomerKycUploadTicket> requestMyKycDocumentUpload({
    required CustomerKycDocumentType type,
    required String contentType,
  });

  Future<void> uploadBytesToPresignedUrl({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  });

  Future<void> deleteMyKycDocument(String documentId);

  Future<CustomerKyc> submitMyKyc();
}
