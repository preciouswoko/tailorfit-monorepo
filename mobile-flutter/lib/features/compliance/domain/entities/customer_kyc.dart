enum CustomerIdType {
  nin('Nin', 'NIN'),
  bvn('Bvn', 'BVN'),
  passport('Passport', 'International Passport'),
  driversLicence('DriversLicence', "Driver's Licence"),
  votersCard('VotersCard', "Voter's Card");

  final String apiValue;
  final String label;

  const CustomerIdType(this.apiValue, this.label);

  static CustomerIdType fromApi(String? raw) {
    final normalized = raw?.trim().toLowerCase() ?? '';
    for (final value in CustomerIdType.values) {
      if (value.apiValue.toLowerCase() == normalized) return value;
    }
    return CustomerIdType.nin;
  }
}

enum CustomerKycStatus {
  draft('Draft', 'Draft'),
  pending('Pending', 'Under review'),
  verified('Verified', 'Verified'),
  rejected('Rejected', 'Needs changes');

  final String apiValue;
  final String label;

  const CustomerKycStatus(this.apiValue, this.label);

  static CustomerKycStatus fromApi(String? raw) {
    final normalized = raw?.trim().toLowerCase() ?? '';
    for (final value in CustomerKycStatus.values) {
      if (value.apiValue.toLowerCase() == normalized) return value;
    }
    return CustomerKycStatus.draft;
  }
}

enum CustomerKycDocumentType {
  idDocument('IdDocument', 'Government ID'),
  selfie('Selfie', 'Selfie (optional)');

  final String apiValue;
  final String label;

  const CustomerKycDocumentType(this.apiValue, this.label);

  static CustomerKycDocumentType fromApi(String? raw) {
    final normalized = raw?.trim().toLowerCase() ?? '';
    for (final value in CustomerKycDocumentType.values) {
      if (value.apiValue.toLowerCase() == normalized) return value;
    }
    return CustomerKycDocumentType.idDocument;
  }
}

class CustomerKycDocument {
  final String documentId;
  final CustomerKycDocumentType type;
  final String contentType;
  final DateTime uploadedAtUtc;
  final String? downloadUrl;

  const CustomerKycDocument({
    required this.documentId,
    required this.type,
    required this.contentType,
    required this.uploadedAtUtc,
    this.downloadUrl,
  });
}

class CustomerKycUploadTicket {
  final String documentId;
  final CustomerKycDocumentType type;
  final String uploadUrl;
  final DateTime expiresAtUtc;

  const CustomerKycUploadTicket({
    required this.documentId,
    required this.type,
    required this.uploadUrl,
    required this.expiresAtUtc,
  });
}

class CustomerKyc {
  final String kycId;
  final String userId;
  final CustomerIdType idType;
  final String maskedIdNumber;
  final CustomerKycStatus status;
  final String? rejectionReason;
  final List<CustomerKycDocument> documents;
  final List<CustomerKycDocumentType> missingDocuments;
  final DateTime? submittedAtUtc;
  final DateTime? reviewedAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const CustomerKyc({
    required this.kycId,
    required this.userId,
    required this.idType,
    required this.maskedIdNumber,
    required this.status,
    required this.rejectionReason,
    required this.documents,
    required this.missingDocuments,
    required this.submittedAtUtc,
    required this.reviewedAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  bool get canEditDetails => status != CustomerKycStatus.pending;

  bool get canEditDocuments =>
      status == CustomerKycStatus.draft || status == CustomerKycStatus.rejected;

  bool get canSubmit => canEditDocuments && missingDocuments.isEmpty;

  CustomerKycDocument? documentOf(CustomerKycDocumentType type) {
    for (final doc in documents) {
      if (doc.type == type) return doc;
    }
    return null;
  }

  String get profileSubtitle {
    switch (status) {
      case CustomerKycStatus.verified:
        return 'Identity verified';
      case CustomerKycStatus.pending:
        return 'Submitted — waiting for review';
      case CustomerKycStatus.rejected:
        return 'Action required — review feedback';
      case CustomerKycStatus.draft:
        return 'Draft saved — finish uploading to submit';
    }
  }
}
