/// An in-app notification as returned by `GET /api/notifications/me`.
class AppNotification {
  final String id;
  final String title;
  final String body;
  final String targetRole;

  /// True when the notification was sent to this user only, not broadcast to a role.
  final bool isDirect;
  final bool read;
  final DateTime createdAtUtc;
  final String? orderId;
  final String? tripId;

  const AppNotification({
    required this.id,
    required this.title,
    required this.body,
    required this.targetRole,
    required this.isDirect,
    required this.read,
    required this.createdAtUtc,
    this.orderId,
    this.tripId,
  });

  AppNotification copyWith({bool? read}) {
    return AppNotification(
      id: id,
      title: title,
      body: body,
      targetRole: targetRole,
      isDirect: isDirect,
      read: read ?? this.read,
      createdAtUtc: createdAtUtc,
      orderId: orderId,
      tripId: tripId,
    );
  }
}
