import 'dart:async';

import '../../../../core/errors/app_failure.dart';
import '../entities/rider_entities.dart';

typedef RiderCoordsProvider = Future<RiderCoords?> Function();
typedef RiderPingSender = Future<RiderLocationPingResult> Function(
  double latitude,
  double longitude,
);
typedef RiderServerOfflineCallback = void Function(String message);
typedef RiderPingAcceptedCallback = void Function(
  RiderLocationPingResult result,
);

/// Schedules `POST /api/riders/me/location` pings at most every [interval]
/// (default 10 seconds) while the rider is online or carrying an active trip.
///
/// - Honours HTTP 429 `nextPingAfterUtc` back-off.
/// - Stops immediately and triggers [onServerForcedOffline] on HTTP 409.
/// - Stops cleanly on [stop] or [dispose] with zero dangling timers.
class RiderLocationPingScheduler {
  static const Duration defaultInterval = Duration(seconds: 10);

  final RiderCoordsProvider _getCoords;
  final RiderPingSender _sendPing;
  final RiderServerOfflineCallback? _onServerForcedOffline;
  final RiderPingAcceptedCallback? _onPingAccepted;
  final Duration interval;
  final DateTime Function() _nowUtc;

  Timer? _timer;
  bool _running = false;
  int _generation = 0;

  RiderLocationPingScheduler({
    required RiderCoordsProvider getCoords,
    required RiderPingSender sendPing,
    RiderServerOfflineCallback? onServerForcedOffline,
    RiderPingAcceptedCallback? onPingAccepted,
    this.interval = defaultInterval,
    DateTime Function()? nowUtc,
  })  : _getCoords = getCoords,
        _sendPing = sendPing,
        _onServerForcedOffline = onServerForcedOffline,
        _onPingAccepted = onPingAccepted,
        _nowUtc = nowUtc ?? (() => DateTime.now().toUtc());

  bool get isRunning => _running;

  void start() {
    if (_running) return;
    _running = true;
    final gen = ++_generation;
    unawaited(_tick(gen));
  }

  void stop() {
    if (!_running && _timer == null) return;
    _running = false;
    _generation++;
    _timer?.cancel();
    _timer = null;
  }

  Future<void> _tick(int gen) async {
    if (!_running || gen != _generation) return;
    Duration nextDelay = interval;

    try {
      final coords = await _getCoords();
      if (!_running || gen != _generation) return;
      if (coords != null) {
        final result = await _sendPing(coords.latitude, coords.longitude);
        if (!_running || gen != _generation) return;
        _onPingAccepted?.call(result);
        final waitUntil = result.nextPingAfterUtc.toUtc().difference(_nowUtc());
        if (waitUntil > nextDelay) {
          nextDelay = waitUntil;
        }
      }
    } on RiderLocationRateLimitedFailure catch (failure) {
      if (!_running || gen != _generation) return;
      final until = failure.nextPingAfterUtc;
      if (until != null) {
        final diff = until.toUtc().difference(_nowUtc());
        nextDelay = diff > Duration.zero ? diff : interval;
      }
    } on ConflictFailure catch (failure) {
      if (!_running || gen != _generation) return;
      stop();
      _onServerForcedOffline?.call(failure.message);
      return;
    } catch (_) {
      // Transient network or GPS error: retry on the next scheduled tick.
    }

    if (!_running || gen != _generation) return;
    _timer?.cancel();
    _timer = Timer(nextDelay, () => unawaited(_tick(gen)));
  }

  void dispose() {
    stop();
  }
}
