import '../../domain/entities/legal_document.dart';

abstract final class LegalModels {
  static LegalDocument documentFromJson(Map<String, dynamic> json) {
    return LegalDocument(
      id: json['id'] as String,
      kind: json['kind'] as String,
      version: json['version'] as String,
      title: json['title'] as String,
      body: json['body'] as String,
      changeSummary: json['changeSummary'] as String?,
      publishedAtUtc: DateTime.parse(json['publishedAtUtc'] as String).toUtc(),
      isPlaceholder: json['isPlaceholder'] as bool? ?? false,
    );
  }

  static AcceptedTerms acceptedFromJson(Map<String, dynamic> json) {
    return AcceptedTerms(
      kind: json['kind'] as String,
      version: json['version'] as String,
      acceptedAtUtc: DateTime.parse(json['acceptedAtUtc'] as String).toUtc(),
    );
  }

  static MyTermsStatus statusFromJson(Map<String, dynamic> json) {
    final pendingRaw = (json['pending'] as List<dynamic>? ?? const []);
    final acceptedRaw = (json['accepted'] as List<dynamic>? ?? const []);
    return MyTermsStatus(
      allAccepted: json['allAccepted'] as bool? ?? false,
      pending: pendingRaw
          .map((e) => documentFromJson(e as Map<String, dynamic>))
          .toList(),
      accepted: acceptedRaw
          .map((e) => acceptedFromJson(e as Map<String, dynamic>))
          .toList(),
    );
  }
}
