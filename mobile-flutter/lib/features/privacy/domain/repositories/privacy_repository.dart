import '../entities/privacy_consent.dart';

/// Read-only view of the caller's consents for the Privacy screen.
abstract interface class PrivacyRepository {
  Future<List<PrivacyConsent>> getConsents();

  Future<void> withdrawConsent(String purpose);
}
