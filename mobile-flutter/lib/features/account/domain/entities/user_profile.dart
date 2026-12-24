import '../../../../shared/entities/gender.dart';

class UserProfile {
  final String userId;
  final String email;
  final String fullName;
  final String role;
  final String? phoneNumber;
  final Gender? gender;
  final String? profilePhotoUrl;
  final int profileUpdateCount;
  final DateTime? lastProfileUpdatedAtUtc;
  final DateTime createdAtUtc;

  const UserProfile({
    required this.userId,
    required this.email,
    required this.fullName,
    required this.role,
    this.phoneNumber,
    this.gender,
    this.profilePhotoUrl,
    this.profileUpdateCount = 0,
    this.lastProfileUpdatedAtUtc,
    required this.createdAtUtc,
  });

  factory UserProfile.fromJson(Map<String, dynamic> json) {
    final lastUpdatedRaw = json['lastProfileUpdatedAtUtc'] as String?;
    return UserProfile(
      userId: (json['userId'] as String?) ?? '',
      email: (json['email'] as String?) ?? '',
      fullName: (json['fullName'] as String?) ?? '',
      role: (json['role'] as String?) ?? 'Customer',
      phoneNumber: json['phoneNumber'] as String?,
      gender: Gender.tryFromApi(json['gender']),
      profilePhotoUrl: json['profilePhotoUrl'] as String?,
      profileUpdateCount: (json['profileUpdateCount'] as num?)?.toInt() ?? 0,
      lastProfileUpdatedAtUtc: lastUpdatedRaw != null && lastUpdatedRaw.isNotEmpty
          ? DateTime.tryParse(lastUpdatedRaw)?.toUtc()
          : null,
      createdAtUtc: DateTime.tryParse((json['createdAtUtc'] as String?) ?? '')
              ?.toUtc() ??
          DateTime.now().toUtc(),
    );
  }
}

class ProfilePhotoUploadTicket {
  final String objectKey;
  final String uploadUrl;
  final String? photoUrl;
  final int expiresInSeconds;

  const ProfilePhotoUploadTicket({
    required this.objectKey,
    required this.uploadUrl,
    this.photoUrl,
    required this.expiresInSeconds,
  });

  factory ProfilePhotoUploadTicket.fromJson(Map<String, dynamic> json) {
    return ProfilePhotoUploadTicket(
      objectKey: (json['objectKey'] as String?) ?? '',
      uploadUrl: (json['uploadUrl'] as String?) ?? '',
      photoUrl: json['photoUrl'] as String?,
      expiresInSeconds: (json['expiresInSeconds'] as num?)?.toInt() ?? 900,
    );
  }
}
