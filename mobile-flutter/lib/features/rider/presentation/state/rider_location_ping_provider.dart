import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../auth/domain/entities/user_role.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/services/rider_location_ping_scheduler.dart';
import '../../domain/services/rider_location_service.dart';
import 'rider_profile_provider.dart';
import 'rider_trips_provider.dart';

final riderPingIntervalProvider = Provider<Duration>((ref) {
  return RiderLocationPingScheduler.defaultInterval;
});

/// Keeps [RiderLocationPingScheduler] and the OS foreground/background location
/// session synchronized with the rider's online status, active trips, and auth
/// session. Stops immediately on offline (with no active trips) or sign-out.
class RiderLocationPingBinder {
  final Ref _ref;
  final RiderLocationService _locationService;
  late final RiderLocationPingScheduler _scheduler;

  RiderLocationPingBinder(this._ref)
      : _locationService = _ref.read(riderLocationServiceProvider) {
    _scheduler = RiderLocationPingScheduler(
      getCoords: _locationService.getCurrentCoordinates,
      sendPing: (lat, lng) => _ref
          .read(riderRepositoryProvider)
          .sendLocationPing(latitude: lat, longitude: lng),
      interval: _ref.read(riderPingIntervalProvider),
      onServerForcedOffline: (message) {
        unawaited(_locationService.stopForegroundSession());
        _ref
            .read(riderProfileControllerProvider.notifier)
            .markForcedOffline(message);
      },
    );
  }

  bool get isPinging => _scheduler.isRunning;

  void sync() {
    final auth = _ref.read(authControllerProvider);
    final isRider = auth.status == AuthStatus.authenticated &&
        auth.session?.role == UserRole.rider;
    if (!isRider) {
      _stop();
      return;
    }

    final isOnline = _ref.read(riderProfileControllerProvider).isOnline;
    final hasActiveTrip =
        _ref.read(riderTripsListControllerProvider).hasActiveTrip;
    if (isOnline || hasActiveTrip) {
      unawaited(_locationService.startForegroundSession());
      _scheduler.start();
    } else {
      _stop();
    }
  }

  void _stop() {
    _scheduler.stop();
    unawaited(_locationService.stopForegroundSession());
  }

  void dispose() {
    _stop();
    _scheduler.dispose();
  }
}

final riderLocationPingBinderProvider =
    Provider<RiderLocationPingBinder>((ref) {
  final binder = RiderLocationPingBinder(ref);
  ref
    ..listen<AuthState>(authControllerProvider, (_, __) => binder.sync())
    ..listen<RiderProfileState>(
      riderProfileControllerProvider,
      (_, __) => binder.sync(),
    )
    ..listen<RiderTripsListState>(
      riderTripsListControllerProvider,
      (_, __) => binder.sync(),
    )
    ..onDispose(binder.dispose);
  binder.sync();
  return binder;
});
