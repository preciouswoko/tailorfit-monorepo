import '../../domain/entities/legal_document.dart';
import '../../domain/repositories/legal_repository.dart';
import '../datasources/legal_remote_datasource.dart';

class LegalRepositoryImpl implements LegalRepository {
  final LegalRemoteDatasource _remote;

  const LegalRepositoryImpl(this._remote);

  @override
  Future<List<LegalDocument>> getCurrentDocuments({String? role}) {
    return _remote.fetchCurrentDocuments(role: role);
  }

  @override
  Future<MyTermsStatus> getMyTermsStatus() => _remote.fetchMyStatus();

  @override
  Future<MyTermsStatus> acceptTerms(List<TermsReference> accepted) {
    return _remote.acceptTerms(accepted);
  }
}
