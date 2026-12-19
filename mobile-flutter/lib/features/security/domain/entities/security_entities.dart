class KnownDevice {
  final String id;
  final String label;
  final DateTime firstSeenAtUtc;
  final DateTime lastSeenAtUtc;
  final String? lastIpAddress;
  final String? lastCountry;
  final bool isCurrent;

  const KnownDevice({
    required this.id,
    required this.label,
    required this.firstSeenAtUtc,
    required this.lastSeenAtUtc,
    this.lastIpAddress,
    this.lastCountry,
    this.isCurrent = false,
  });
}

class SecurityEvent {
  final String id;
  final String userId;
  final String type;
  final DateTime createdAtUtc;
  final String? ipAddress;
  final String? country;
  final double? latitude;
  final double? longitude;
  final String? deviceLabel;
  final String? detail;

  const SecurityEvent({
    required this.id,
    required this.userId,
    required this.type,
    required this.createdAtUtc,
    this.ipAddress,
    this.country,
    this.latitude,
    this.longitude,
    this.deviceLabel,
    this.detail,
  });

  String get displayTitle {
    switch (type) {
      case 'SignUp':
        return 'Account created';
      case 'SignIn':
        return 'Signed in';
      case 'SignInFailed':
        return 'Failed sign-in attempt';
      case 'SignInChallenged':
        return 'Sign-in verification requested';
      case 'NewDevice':
        return 'New device signed in';
      case 'NewCountry':
        return 'Unusual sign-in location';
      case 'RepeatedFailedSignIns':
        return 'Repeated failed sign-ins';
      case 'DeviceRemoved':
        return 'Device signed out';
      case 'SignedOutEverywhere':
        return 'Signed out everywhere';
      case 'DormantAlert':
        return 'Dormant account alert';
      case 'KycSubmitted':
        return 'KYC submitted';
      case 'DeletionRequested':
        return 'Account deletion requested';
      case 'DeletionCancelled':
        return 'Account deletion cancelled';
      default:
        return type;
    }
  }
}

class SecurityEventPage {
  final List<SecurityEvent> items;
  final int page;
  final int pageSize;
  final int total;

  const SecurityEventPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}
