import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../auth/domain/entities/user_role.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/services/rider_location_ping_scheduler.dart';
import '../../domain/services/rider_location_service.dart';
import 'rider_profile_provider.dart';

final riderPingIntervalProvider = Provider<Duration>((ref) {
  return RiderLocationPingScheduler.defaultInterval;
});

/// Keeps [RiderLocationPingScheduler] and the OS foreground/background location
/// session synchronized with the rider's online status and auth session.
///
/// - Sends pings ONLY while authenticated as [UserRole.rider] and `isOnline` is
///   true (the backend rejects pings from offline riders with HTTP 409).
/// - On HTTP 409, stops immediately and re-fetches `/api/riders/me` to confirm
///   whether the rider was taken offline vs hit a concurrent-write race:
///   - If offline: marks forced-offline and refuses to restart until `isOnline`
///     transitions from `false` to `true`.
///   - If still online: resumes after one full ping interval (never a tight loop).
class RiderLocationPingBinder {
  final Ref _ref;
  final RiderLocationService _locationService;
  final Duration _interval;
  late final RiderLocationPingScheduler _scheduler;

  bool _disposed = false;
  bool _stoppedByConflict = false;
  bool _lastObservedOnline = false;
  Timer? _conflictResumeTimer;

  RiderLocationPingBinder(this._ref)
      : _locationService = _ref.read(riderLocationServiceProvider),
        _interval = _ref.read(riderPingIntervalProvider) {
    _scheduler = RiderLocationPingScheduler(
      getCoords: _locationService.getCurrentCoordinates,
      sendPing: (lat, lng) => _ref
          .read(riderRepositoryProvider)
          .sendLocationPing(latitude: lat, longitude: lng),
      interval: _interval,
      onServerForcedOffline: (message) {
        unawaited(_handlePingConflict(message));
      },
    );
  }

  bool get isPinging => _scheduler.isRunning;

  Future<void> _handlePingConflict(String message) async {
    _stoppedByConflict = true;
    _conflictResumeTimer?.cancel();
    _conflictResumeTimer = null;
    await _locationService.stopForegroundSession();
    if (_disposed) return;

    // Re-fetch /api/riders/me to distinguish an offline rider from a transient
    // concurrent-change 409 race.
    final profileController =
        _ref.read(riderProfileControllerProvider.notifier);
    try {
      await profileController.load(silent: true);
    } catch (_) {
      // Fall through: treat as offline if we cannot verify status.
    }
    if (_disposed) return;

    final profileState = _ref.read(riderProfileControllerProvider);
    final isStillOnline = profileState.isOnline && profileState.error == null;
    if (!isStillOnline) {
      _lastObservedOnline = false;
      profileController.markForcedOffline(message);
      return;
    }

    // Still online on server (ChangedConcurrently race): back off for one full
    // interval before resuming so we never spin in a tight loop.
    _conflictResumeTimer = Timer(_interval, () {
      if (_disposed) return;
      _stoppedByConflict = false;
      sync();
    });
  }

  void sync() {
    if (_disposed) return;
    final auth = _ref.read(authControllerProvider);
    final isRider = auth.status == AuthStatus.authenticated &&
        auth.session?.role == UserRole.rider;
    if (!isRider) {
      _lastObservedOnline = false;
      _stoppedByConflict = false;
      _stop();
      return;
    }

    final isOnline = _ref.read(riderProfileControllerProvider).isOnline;
    if (!isOnline) {
      _lastObservedOnline = false;
      _stop();
      return;
    }

    // Only clear a conflict latch when `isOnline` explicitly flips false -> true.
    if (!_lastObservedOnline && isOnline) {
      _stoppedByConflict = false;
    }
    _lastObservedOnline = isOnline;

    if (_stoppedByConflict) return;

    unawaited(_locationService.startForegroundSession());
    _scheduler.start();
  }

  void _stop() {
    _conflictResumeTimer?.cancel();
    _conflictResumeTimer = null;
    _scheduler.stop();
    unawaited(_locationService.stopForegroundSession());
  }

  void dispose() {
    _disposed = true;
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
    ..onDispose(binder.dispose);
  binder.sync();
  return binder;
});
