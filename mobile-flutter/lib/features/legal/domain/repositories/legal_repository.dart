import '../entities/legal_document.dart';

abstract interface class LegalRepository {
  Future<List<LegalDocument>> getCurrentDocuments({String? role});
  Future<MyTermsStatus> getMyTermsStatus();
  Future<MyTermsStatus> acceptTerms(List<TermsReference> accepted);
}
