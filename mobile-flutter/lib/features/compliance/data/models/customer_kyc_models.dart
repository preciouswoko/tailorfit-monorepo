import '../../domain/entities/customer_kyc.dart';

abstract final class CustomerKycModels {
  static CustomerKyc fromJson(Map<String, dynamic> json) {
    final rawDocs = json['documents'] as List<dynamic>? ?? const [];
    final rawMissing = json['missingDocuments'] as List<dynamic>? ?? const [];
    return CustomerKyc(
      kycId: json['kycId'] as String? ?? '',
      userId: json['userId'] as String? ?? '',
      idType: CustomerIdType.fromApi(json['idType'] as String?),
      maskedIdNumber: json['idNumber'] as String? ?? '',
      status: CustomerKycStatus.fromApi(json['status'] as String?),
      rejectionReason: json['rejectionReason'] as String?,
      documents: rawDocs
          .whereType<Map<String, dynamic>>()
          .map(documentFromJson)
          .toList(),
      missingDocuments: rawMissing
          .map((e) => CustomerKycDocumentType.fromApi(e?.toString()))
          .toList(),
      submittedAtUtc: _parseDate(json['submittedAtUtc']),
      reviewedAtUtc: _parseDate(json['reviewedAtUtc']),
      createdAtUtc: _parseDate(json['createdAtUtc']) ?? DateTime.now().toUtc(),
      updatedAtUtc: _parseDate(json['updatedAtUtc']) ?? DateTime.now().toUtc(),
    );
  }

  static CustomerKycDocument documentFromJson(Map<String, dynamic> json) {
    return CustomerKycDocument(
      documentId: json['documentId'] as String? ?? '',
      type: CustomerKycDocumentType.fromApi(json['type'] as String?),
      contentType: json['contentType'] as String? ?? '',
      uploadedAtUtc:
          _parseDate(json['uploadedAtUtc']) ?? DateTime.now().toUtc(),
      downloadUrl: json['downloadUrl'] as String?,
    );
  }

  static CustomerKycUploadTicket uploadTicketFromJson(
    Map<String, dynamic> json,
  ) {
    return CustomerKycUploadTicket(
      documentId: json['documentId'] as String? ?? '',
      type: CustomerKycDocumentType.fromApi(json['type'] as String?),
      uploadUrl: json['uploadUrl'] as String? ?? '',
      expiresAtUtc: _parseDate(json['expiresAtUtc']) ??
          DateTime.now().toUtc().add(const Duration(minutes: 15)),
    );
  }

  static DateTime? _parseDate(Object? value) {
    if (value is String && value.isNotEmpty) {
      return DateTime.tryParse(value);
    }
    return null;
  }
}
