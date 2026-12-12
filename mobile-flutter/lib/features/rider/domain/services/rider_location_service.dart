import '../entities/rider_entities.dart';

enum RiderLocationPermissionState {
  granted,
  denied,
  deniedForever,
  serviceDisabled,
}

/// Pure domain contract for rider location lookups and foreground/background
/// tracking sessions. Implementations live in `data/services/`.
abstract interface class RiderLocationService {
  Future<RiderLocationPermissionState> checkPermission();
  Future<RiderLocationPermissionState> requestPermission();
  Future<RiderCoords?> getCurrentCoordinates();
  Future<void> startForegroundSession();
  Future<void> stopForegroundSession();
}

/// Pure domain contract for external `tel:` calls and navigation apps.
abstract interface class RiderExternalLauncher {
  Future<void> callPhone(String phoneNumber);
  Future<void> navigateTo({
    required double latitude,
    required double longitude,
    String? label,
  });
}
