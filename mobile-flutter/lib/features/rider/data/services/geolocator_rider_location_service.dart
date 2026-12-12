import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:geolocator/geolocator.dart';

import '../../../../core/errors/app_failure.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/services/rider_location_service.dart';

/// `geolocator`-backed implementation of [RiderLocationService].
///
/// Drops cached stream positions older than [maxCachedFixAge] (default 30s)
/// or on stream errors, falling back to a fresh `getCurrentPosition` fix.
class GeolocatorRiderLocationService implements RiderLocationService {
  static const Duration maxCachedFixAge = Duration(seconds: 30);

  final DateTime Function() _nowUtc;
  StreamSubscription<Position>? _foregroundSub;
  RiderCoords? _latestFromStream;
  DateTime? _latestFromStreamAtUtc;

  GeolocatorRiderLocationService({DateTime Function()? nowUtc})
      : _nowUtc = nowUtc ?? (() => DateTime.now().toUtc());

  /// Visible for testing stale-fix expiry without requiring platform GPS.
  @visibleForTesting
  void recordStreamFixForTesting(RiderCoords coords, DateTime recordedAtUtc) {
    _latestFromStream = coords;
    _latestFromStreamAtUtc = recordedAtUtc.toUtc();
  }

  /// Returns the cached stream fix only if it is within [maxCachedFixAge].
  @visibleForTesting
  RiderCoords? freshCachedFix() {
    final cached = _latestFromStream;
    final recordedAt = _latestFromStreamAtUtc;
    if (cached == null || recordedAt == null) return null;
    if (_nowUtc().difference(recordedAt) > maxCachedFixAge) {
      _latestFromStream = null;
      _latestFromStreamAtUtc = null;
      return null;
    }
    return cached;
  }

  @override
  Future<RiderLocationPermissionState> checkPermission() async {
    final enabled = await Geolocator.isLocationServiceEnabled();
    if (!enabled) return RiderLocationPermissionState.serviceDisabled;
    final perm = await Geolocator.checkPermission();
    return _mapPermission(perm);
  }

  @override
  Future<RiderLocationPermissionState> requestPermission() async {
    final enabled = await Geolocator.isLocationServiceEnabled();
    if (!enabled) return RiderLocationPermissionState.serviceDisabled;
    var perm = await Geolocator.checkPermission();
    if (perm == LocationPermission.denied) {
      perm = await Geolocator.requestPermission();
    }
    return _mapPermission(perm);
  }

  static RiderLocationPermissionState _mapPermission(LocationPermission perm) {
    return switch (perm) {
      LocationPermission.always ||
      LocationPermission.whileInUse =>
        RiderLocationPermissionState.granted,
      LocationPermission.deniedForever =>
        RiderLocationPermissionState.deniedForever,
      LocationPermission.denied ||
      LocationPermission.unableToDetermine =>
        RiderLocationPermissionState.denied,
    };
  }

  @override
  Future<void> startForegroundSession() async {
    if (_foregroundSub != null) return;
    try {
      final settings = _buildLocationSettings();
      _foregroundSub = Geolocator.getPositionStream(
        locationSettings: settings,
      ).listen(
        (pos) {
          _latestFromStream = RiderCoords(
            latitude: pos.latitude,
            longitude: pos.longitude,
          );
          _latestFromStreamAtUtc = _nowUtc();
        },
        onError: (_) {
          // Clear stale fix so pings fall back to a fresh position request.
          _latestFromStream = null;
          _latestFromStreamAtUtc = null;
        },
      );
    } catch (_) {
      // Fall back to on-demand getCurrentPosition when stream is unavailable.
    }
  }

  @override
  Future<void> stopForegroundSession() async {
    await _foregroundSub?.cancel();
    _foregroundSub = null;
    _latestFromStream = null;
    _latestFromStreamAtUtc = null;
  }

  @override
  Future<RiderCoords?> getCurrentCoordinates() async {
    final cached = freshCachedFix();
    if (cached != null) return cached;
    try {
      final enabled = await Geolocator.isLocationServiceEnabled();
      if (!enabled) return null;
      final perm = await Geolocator.checkPermission();
      if (perm != LocationPermission.always &&
          perm != LocationPermission.whileInUse) {
        return null;
      }
      final pos = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
          timeLimit: Duration(seconds: 8),
        ),
      );
      return RiderCoords(latitude: pos.latitude, longitude: pos.longitude);
    } catch (_) {
      return null;
    }
  }

  LocationSettings _buildLocationSettings() {
    if (!kIsWeb && defaultTargetPlatform == TargetPlatform.android) {
      return AndroidSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: 10,
        intervalDuration: const Duration(seconds: 8),
        foregroundNotificationConfig: const ForegroundNotificationConfig(
          notificationTitle: 'TailorFit Rider',
          notificationText:
              "TailorFit is sharing your location while you're online",
          enableWakeLock: true,
        ),
      );
    }
    if (!kIsWeb && defaultTargetPlatform == TargetPlatform.iOS) {
      return AppleSettings(
        accuracy: LocationAccuracy.high,
        activityType: ActivityType.automotiveNavigation,
        distanceFilter: 10,
        pauseLocationUpdatesAutomatically: false,
        allowBackgroundLocationUpdates: true,
      );
    }
    return const LocationSettings(
      accuracy: LocationAccuracy.high,
      distanceFilter: 10,
    );
  }
}

/// `url_launcher`-backed implementation of [RiderExternalLauncher].
class UrlLauncherRiderExternalLauncher implements RiderExternalLauncher {
  final Future<bool> Function(Uri uri) _launch;

  UrlLauncherRiderExternalLauncher(this._launch);

  @override
  Future<void> callPhone(String phoneNumber) async {
    final cleaned = phoneNumber.trim();
    if (cleaned.isEmpty) return;
    final uri = Uri(scheme: 'tel', path: cleaned);
    final launched = await _launch(uri);
    if (!launched) {
      throw const UnknownFailure('Could not open the phone dialler.');
    }
  }

  @override
  Future<void> navigateTo({
    required double latitude,
    required double longitude,
    String? label,
  }) async {
    final uri = Uri.https('www.google.com', '/maps/search/', {
      'api': '1',
      'query': '$latitude,$longitude',
    });
    final launched = await _launch(uri);
    if (!launched) {
      throw const UnknownFailure('Could not open a maps app for navigation.');
    }
  }
}
