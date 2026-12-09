import '../entities/app_notification.dart';

abstract interface class NotificationsRepository {
  Future<List<AppNotification>> listMine();

  Future<void> markRead(String notificationId);

  /// Marks every visible notification read and returns the number of new rows written.
  Future<int> markAllRead();
}
