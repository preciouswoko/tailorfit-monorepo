enum DueDiligenceLevel {
  none('None', 'Not started'),
  basic('Basic', 'Basic'),
  verified('Verified', 'Verified');

  final String apiValue;
  final String label;

  const DueDiligenceLevel(this.apiValue, this.label);

  static DueDiligenceLevel fromApi(String? raw) {
    switch (raw?.trim().toLowerCase()) {
      case 'basic':
        return DueDiligenceLevel.basic;
      case 'verified':
        return DueDiligenceLevel.verified;
      case 'none':
      default:
        return DueDiligenceLevel.none;
    }
  }
}

enum GuarantorStatus {
  pending('Pending'),
  verified('Verified'),
  rejected('Rejected');

  final String apiValue;
  const GuarantorStatus(this.apiValue);

  static GuarantorStatus fromApi(String? raw) {
    switch (raw?.trim().toLowerCase()) {
      case 'verified':
        return GuarantorStatus.verified;
      case 'rejected':
        return GuarantorStatus.rejected;
      case 'pending':
      default:
        return GuarantorStatus.pending;
    }
  }
}

enum GuarantorIdType {
  nin('NIN', 'National Identification Number (NIN)'),
  passport('Passport', 'International Passport'),
  driversLicence('DriversLicence', "Driver's Licence"),
  votersCard('VotersCard', "Voter's Card");

  final String apiValue;
  final String displayLabel;

  const GuarantorIdType(this.apiValue, this.displayLabel);

  static GuarantorIdType fromApi(String? raw) {
    switch (raw?.trim().toLowerCase()) {
      case 'passport':
        return GuarantorIdType.passport;
      case 'driverslicence':
        return GuarantorIdType.driversLicence;
      case 'voterscard':
        return GuarantorIdType.votersCard;
      case 'nin':
      default:
        return GuarantorIdType.nin;
    }
  }
}

class NextOfKin {
  final String fullName;
  final String relationship;
  final String phoneNumber;
  final String address;

  const NextOfKin({
    required this.fullName,
    required this.relationship,
    required this.phoneNumber,
    required this.address,
  });

  Map<String, dynamic> toJson() => {
        'fullName': fullName.trim(),
        'relationship': relationship.trim(),
        'phoneNumber': phoneNumber.trim(),
        'address': address.trim(),
      };
}

class GuarantorInput {
  final String fullName;
  final String phoneNumber;
  final String? email;
  final String address;
  final String occupation;
  final String relationship;
  final GuarantorIdType idType;
  final String idNumber;

  const GuarantorInput({
    required this.fullName,
    required this.phoneNumber,
    this.email,
    required this.address,
    required this.occupation,
    required this.relationship,
    required this.idType,
    required this.idNumber,
  });

  Map<String, dynamic> toJson() => {
        'fullName': fullName.trim(),
        'phoneNumber': phoneNumber.trim(),
        if (email != null && email!.trim().isNotEmpty) 'email': email!.trim(),
        'address': address.trim(),
        'occupation': occupation.trim(),
        'relationship': relationship.trim(),
        'idType': idType.apiValue,
        'idNumber': idNumber.trim(),
      };
}

class Guarantor {
  static const int maxPerUser = 2;

  final String id;
  final String fullName;
  final String phoneNumber;
  final String? email;
  final String address;
  final String occupation;
  final String relationship;
  final GuarantorIdType idType;
  final String idNumber;
  final GuarantorStatus status;
  final String? rejectionReason;
  final DateTime createdAtUtc;
  final DateTime? decidedAtUtc;

  const Guarantor({
    required this.id,
    required this.fullName,
    required this.phoneNumber,
    this.email,
    required this.address,
    required this.occupation,
    required this.relationship,
    required this.idType,
    required this.idNumber,
    required this.status,
    this.rejectionReason,
    required this.createdAtUtc,
    this.decidedAtUtc,
  });

  bool get isEditableByUser => status != GuarantorStatus.verified;
}

class DueDiligenceStatus {
  final String userId;
  final String role;
  final DueDiligenceLevel level;
  final List<String> missing;
  final NextOfKin? nextOfKin;
  final List<Guarantor> guarantors;
  final int guarantorsRequired;
  final bool canRiderGoOnline;

  const DueDiligenceStatus({
    required this.userId,
    required this.role,
    required this.level,
    required this.missing,
    required this.nextOfKin,
    required this.guarantors,
    required this.guarantorsRequired,
    required this.canRiderGoOnline,
  });

  bool get canAddGuarantor => guarantors.length < Guarantor.maxPerUser;
}
