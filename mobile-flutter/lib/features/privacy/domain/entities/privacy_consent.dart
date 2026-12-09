/// Consent purposes the app shows on the Privacy screen.
abstract final class PrivacyPurposes {
  static const String bodyScanProcessing = 'BodyScanProcessing';

  static const List<String> all = [bodyScanProcessing];

  static String label(String purpose) => switch (purpose) {
        bodyScanProcessing => 'Body Scan Processing',
        _ => purpose,
      };
}

class PrivacyConsent {
  final String purpose;
  final String policyVersion;
  final DateTime grantedAtUtc;

  const PrivacyConsent({
    required this.purpose,
    required this.policyVersion,
    required this.grantedAtUtc,
  });

  String get displayPurpose => PrivacyPurposes.label(purpose);
}
