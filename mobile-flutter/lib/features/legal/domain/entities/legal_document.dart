class TermsReference {
  final String kind;
  final String version;

  const TermsReference({required this.kind, required this.version});

  Map<String, dynamic> toJson() => {'kind': kind, 'version': version};
}

class LegalDocument {
  final String id;
  final String kind;
  final String version;
  final String title;
  final String body;
  final String? changeSummary;
  final DateTime publishedAtUtc;
  final bool isPlaceholder;

  const LegalDocument({
    required this.id,
    required this.kind,
    required this.version,
    required this.title,
    required this.body,
    required this.publishedAtUtc,
    required this.isPlaceholder,
    this.changeSummary,
  });

  /// Tailors and riders pay for fabric damaged or lost through their fault.
  static const fabricLiabilityKind = 'FabricLiability';

  bool get isFabricLiability => kind == fabricLiabilityKind;

  TermsReference toReference() => TermsReference(kind: kind, version: version);
}

class AcceptedTerms {
  final String kind;
  final String version;
  final DateTime acceptedAtUtc;

  const AcceptedTerms({
    required this.kind,
    required this.version,
    required this.acceptedAtUtc,
  });
}

class MyTermsStatus {
  final bool allAccepted;
  final List<LegalDocument> pending;
  final List<AcceptedTerms> accepted;

  const MyTermsStatus({
    required this.allAccepted,
    required this.pending,
    required this.accepted,
  });
}
