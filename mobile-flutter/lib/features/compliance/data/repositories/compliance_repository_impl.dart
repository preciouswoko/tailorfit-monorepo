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
}
