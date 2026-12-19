import 'dart:typed_data';

import '../../domain/entities/customer_kyc.dart';
import '../../domain/entities/due_diligence.dart';
import '../../domain/repositories/compliance_repository.dart';
import '../datasources/compliance_remote_datasource.dart';

class ComplianceRepositoryImpl implements ComplianceRepository {
  final ComplianceRemoteDatasource _remote;

  const ComplianceRepositoryImpl(this._remote);

  @override
  Future<DueDiligenceStatus> getMyStatus() => _remote.getMyStatus();

  @override
  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin) =>
      _remote.saveNextOfKin(nextOfKin);

  @override
  Future<Guarantor> addGuarantor(GuarantorInput input) =>
      _remote.addGuarantor(input);

  @override
  Future<Guarantor> updateGuarantor(
    String guarantorId,
    GuarantorInput input,
  ) =>
      _remote.updateGuarantor(guarantorId, input);

  @override
  Future<void> deleteGuarantor(String guarantorId) =>
      _remote.deleteGuarantor(guarantorId);

  @override
  Future<CustomerKyc?> getMyKyc() => _remote.getMyKyc();

  @override
  Future<CustomerKyc> saveMyKyc({
    required CustomerIdType idType,
    required String idNumber,
  }) =>
      _remote.saveMyKyc(idType: idType, idNumber: idNumber);

  @override
  Future<CustomerKycUploadTicket> requestMyKycDocumentUpload({
    required CustomerKycDocumentType type,
    required String contentType,
  }) =>
      _remote.requestMyKycDocumentUpload(type: type, contentType: contentType);

  @override
  Future<void> uploadBytesToPresignedUrl({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) =>
      _remote.uploadBytesToPresignedUrl(
        uploadUrl: uploadUrl,
        bytes: bytes,
        contentType: contentType,
      );

  @override
  Future<void> deleteMyKycDocument(String documentId) =>
      _remote.deleteMyKycDocument(documentId);

  @override
  Future<CustomerKyc> submitMyKyc() => _remote.submitMyKyc();
}
