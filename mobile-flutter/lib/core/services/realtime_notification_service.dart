import 'package:signalr_netcore/signalr_client.dart';

class RealtimeNotificationService {
  HubConnection? _connection;

  Future<void> connect({
    required String hubUrl,
    required Future<String> Function() accessTokenFactory,
    required void Function(Map<String, dynamic> payload) onNotification,
  }) async {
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

    await _connection!.start();
  }

  Future<void> disconnect() async {
    await _connection?.stop();
  }
}
