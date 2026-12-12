import '../../domain/entities/app_notification.dart';

abstract final class NotificationModels {
  static AppNotification fromJson(Map<String, dynamic> json) {
    return AppNotification(
      id: (json['id'] ?? '').toString(),
      title: (json['title'] ?? '').toString(),
      body: (json['body'] ?? '').toString(),
      targetRole: (json['targetRole'] ?? '').toString(),
      isDirect: json['userId'] != null,
      read: json['read'] == true,
      createdAtUtc: parseDate(json['createdAtUtc']),
      orderId: _nullableString(json['orderId']),
      tripId: _nullableString(json['tripId']),
    );
  }

  static String? _nullableString(Object? raw) {
    if (raw == null) return null;
    final trimmed = raw.toString().trim();
    return trimmed.isEmpty ? null : trimmed;
  }

  static List<AppNotification> listFromJson(List<dynamic> raw) =>
      raw.whereType<Map<String, dynamic>>().map(fromJson).toList();

  static int markedFromJson(Map<String, dynamic> json) =>
      (json['marked'] as num?)?.toInt() ?? 0;

  static DateTime parseDate(Object? raw) {
    if (raw is String) {
      return DateTime.tryParse(raw)?.toUtc() ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
    }
    return DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
  }
}
