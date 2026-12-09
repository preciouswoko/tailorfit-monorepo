import '../../domain/entities/privacy_consent.dart';

abstract final class PrivacyModels {
  static PrivacyConsent consentFromJson(Map<String, dynamic> json) {
    return PrivacyConsent(
      purpose: (json['purpose'] ?? '').toString(),
      policyVersion: (json['policyVersion'] ?? '').toString(),
      grantedAtUtc: parseDate(json['grantedAtUtc']),
    );
  }

  static List<PrivacyConsent> consentsFromProfile(Map<String, dynamic> json) {
    final raw = json['consents'];
    if (raw is! List) return const [];
    return raw.whereType<Map<String, dynamic>>().map(consentFromJson).toList();
  }

  static DateTime parseDate(Object? raw) {
    if (raw is String) {
      return DateTime.tryParse(raw)?.toUtc() ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
    }
    return DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
  }
}
