import 'dart:async';

import 'package:signalr_netcore/signalr_client.dart';

/// Manages the single app-wide SignalR connection to `/hubs/tailorfit` and
/// allows features to subscribe to named hub events (e.g. `TripLocation`).
class RealtimeNotificationService {
  HubConnection? _connection;
  final Map<String, StreamController<Map<String, dynamic>>> _eventControllers =
      {};
  final Set<String> _registeredEvents = {};

  /// Returns a broadcast stream for [eventName] on the shared SignalR hub.
  /// Safe to call before or after [connect]; listeners survive reconnects.
  Stream<Map<String, dynamic>> onEvent(String eventName) {
    final controller = _eventControllers.putIfAbsent(
      eventName,
      () => StreamController<Map<String, dynamic>>.broadcast(),
    );
    _registerOnConnection(eventName, controller);
    return controller.stream;
  }

  void _registerOnConnection(
    String eventName,
    StreamController<Map<String, dynamic>> controller,
  ) {
    final connection = _connection;
    if (connection == null || _registeredEvents.contains(eventName)) return;
    _registeredEvents.add(eventName);
    connection.on(eventName, (args) {
      if (args != null && args.isNotEmpty && args.first is Map) {
        if (!controller.isClosed) {
          controller.add(Map<String, dynamic>.from(args.first as Map));
        }
      }
    });
  }

  /// Injects a test event into [eventName] listeners without a live hub.
  void emitTestEvent(String eventName, Map<String, dynamic> payload) {
    final controller = _eventControllers[eventName];
    if (controller != null && !controller.isClosed) {
      controller.add(Map<String, dynamic>.from(payload));
    }
  }

  Future<void> connect({
    required String hubUrl,
    required Future<String> Function() accessTokenFactory,
    required void Function(Map<String, dynamic> payload) onNotification,
  }) async {
    _registeredEvents.clear();
    _connection = HubConnectionBuilder()
        .withUrl(
          hubUrl,
          options: HttpConnectionOptions(
            accessTokenFactory: accessTokenFactory,
          ),
        )
        .withAutomaticReconnect()
        .build();

    _connection!.on('NotificationReceived', (args) {
      if (args != null && args.isNotEmpty && args.first is Map) {
        onNotification(Map<String, dynamic>.from(args.first as Map));
      }
    });

    for (final entry in _eventControllers.entries) {
      _registerOnConnection(entry.key, entry.value);
    }

    await _connection!.start();
  }

  Future<void> disconnect() async {
    _registeredEvents.clear();
    final conn = _connection;
    _connection = null;
    await conn?.stop();
  }

  Future<void> dispose() async {
    await disconnect();
    for (final controller in _eventControllers.values) {
      await controller.close();
    }
    _eventControllers.clear();
  }
}
