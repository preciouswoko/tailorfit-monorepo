import '../entities/due_diligence.dart';

abstract interface class ComplianceRepository {
  Future<DueDiligenceStatus> getMyStatus();

  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin);

  Future<Guarantor> addGuarantor(GuarantorInput input);

  Future<Guarantor> updateGuarantor(String guarantorId, GuarantorInput input);

  Future<void> deleteGuarantor(String guarantorId);
}
