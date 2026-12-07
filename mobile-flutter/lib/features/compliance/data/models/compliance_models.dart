import '../../domain/entities/due_diligence.dart';

abstract final class ComplianceModels {
  static NextOfKin nextOfKinFromJson(Map<String, dynamic> json) {
    return NextOfKin(
      fullName: json['fullName'] as String,
      relationship: json['relationship'] as String,
      phoneNumber: json['phoneNumber'] as String,
      address: json['address'] as String,
    );
  }

  static Guarantor guarantorFromJson(Map<String, dynamic> json) {
    return Guarantor(
      id: json['id'] as String,
      fullName: json['fullName'] as String,
      phoneNumber: json['phoneNumber'] as String,
      email: json['email'] as String?,
      address: json['address'] as String,
      occupation: json['occupation'] as String,
      relationship: json['relationship'] as String,
      idType: GuarantorIdType.fromApi(json['idType'] as String?),
      idNumber: json['idNumber'] as String,
      status: GuarantorStatus.fromApi(json['status'] as String?),
      rejectionReason: json['rejectionReason'] as String?,
      createdAtUtc: DateTime.parse(json['createdAtUtc'] as String).toUtc(),
      decidedAtUtc: json['decidedAtUtc'] == null
          ? null
          : DateTime.parse(json['decidedAtUtc'] as String).toUtc(),
    );
  }

  static DueDiligenceStatus statusFromJson(Map<String, dynamic> json) {
    final rawKin = json['nextOfKin'];
    final rawGuarantors = (json['guarantors'] as List<dynamic>? ?? const []);
    final rawMissing = (json['missing'] as List<dynamic>? ?? const []);

    return DueDiligenceStatus(
      userId: json['userId'] as String,
      role: json['role'] as String,
      level: DueDiligenceLevel.fromApi(json['level'] as String?),
      missing: rawMissing.map((e) => e.toString()).toList(),
      nextOfKin:
          rawKin is Map<String, dynamic> ? nextOfKinFromJson(rawKin) : null,
      guarantors: rawGuarantors
          .map((e) => guarantorFromJson(e as Map<String, dynamic>))
          .toList(),
      guarantorsRequired: (json['guarantorsRequired'] as num?)?.toInt() ?? 0,
      canRiderGoOnline: (json['canRiderGoOnline'] as bool?) ?? false,
    );
  }
}
