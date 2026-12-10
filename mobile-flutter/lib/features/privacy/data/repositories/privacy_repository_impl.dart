import '../../domain/entities/privacy_consent.dart';
import '../../domain/repositories/privacy_repository.dart';
import '../datasources/privacy_remote_datasource.dart';

class PrivacyRepositoryImpl implements PrivacyRepository {
  final PrivacyRemoteDatasource _remote;

  const PrivacyRepositoryImpl(this._remote);

  @override
  Future<List<PrivacyConsent>> getConsents() => _remote.getConsents();

  @override
  Future<void> withdrawConsent(String purpose) =>
      _remote.withdrawConsent(purpose);
}
