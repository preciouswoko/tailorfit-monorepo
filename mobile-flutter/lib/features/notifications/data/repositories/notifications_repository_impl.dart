import '../../domain/entities/app_notification.dart';
import '../../domain/repositories/notifications_repository.dart';
import '../datasources/notifications_remote_datasource.dart';

class NotificationsRepositoryImpl implements NotificationsRepository {
  final NotificationsRemoteDatasource _remote;

  const NotificationsRepositoryImpl(this._remote);

  @override
  Future<List<AppNotification>> listMine() => _remote.listMine();

  @override
  Future<void> markRead(String notificationId) =>
      _remote.markRead(notificationId);

  @override
  Future<int> markAllRead() => _remote.markAllRead();
}
