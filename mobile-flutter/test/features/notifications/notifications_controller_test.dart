import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/notifications/domain/entities/app_notification.dart';
import 'package:tailorfit_mobile/features/notifications/domain/repositories/notifications_repository.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_provider.dart';

AppNotification _notification(
  String id, {
  bool read = false,
  String title = 'Order update',
}) {
  return AppNotification(
    id: id,
    title: title,
    body: 'Body for $id',
    targetRole: 'Customer',
    isDirect: true,
    read: read,
    createdAtUtc: DateTime.utc(2026, 12, 8),
  );
}

class _FakeRepository implements NotificationsRepository {
  _FakeRepository(this.items);

  List<AppNotification> items;
  final List<String> markedIds = [];
  bool failMarkRead = false;
  bool failMarkAll = false;
  Object? failListWith;
  int listCalls = 0;

  @override
  Future<List<AppNotification>> listMine() async {
    listCalls++;
    if (failListWith != null) throw failListWith!;
    return items;
  }

  @override
  Future<void> markRead(String notificationId) async {
    if (failMarkRead) throw const NetworkFailure();
    markedIds.add(notificationId);
    items = [
      for (final item in items)
        item.id == notificationId ? item.copyWith(read: true) : item,
    ];
  }

  @override
  Future<int> markAllRead() async {
    if (failMarkAll) throw const NetworkFailure();
    final unread = items.where((item) => !item.read).length;
    items = [for (final item in items) item.copyWith(read: true)];
    return unread;
  }
}

void main() {
  group('NotificationsController', () {
    test('reports the unread count after refresh', () async {
      final repository = _FakeRepository([
        _notification('n-1'),
        _notification('n-2', read: true),
        _notification('n-3'),
      ]);
      final controller = NotificationsController(repository);

      await controller.refresh();

      expect(controller.state.items, hasLength(3));
      expect(controller.state.unreadCount, 2);
      expect(controller.state.canMarkAllRead, isTrue);
      expect(controller.state.hasLoaded, isTrue);
    });

    test('marks a notification read optimistically', () async {
      final repository = _FakeRepository([_notification('n-1')]);
      final controller = NotificationsController(repository);
      await controller.refresh();

      final outcome = await controller.markRead('n-1');

      expect(outcome, MarkReadOutcome.marked);
      expect(controller.state.unreadCount, 0);
      expect(repository.markedIds, ['n-1']);
    });

    test('rolls the optimistic update back when the call fails', () async {
      final repository = _FakeRepository([_notification('n-1')])
        ..failMarkRead = true;
      final controller = NotificationsController(repository);
      await controller.refresh();

      final outcome = await controller.markRead('n-1');

      expect(outcome, MarkReadOutcome.failed);
      expect(controller.state.unreadCount, 1);
      expect(controller.state.items.single.read, isFalse);
    });

    test('drops an item the server says is gone and refreshes', () async {
      final repository = _GoneRepository([_notification('n-1')]);
      final controller = NotificationsController(repository);
      await controller.refresh();

      final outcome = await controller.markRead('n-1');

      expect(outcome, MarkReadOutcome.gone);
      expect(controller.state.items, isEmpty);
      expect(repository.listCalls, 2);
    });

    test('mark all read clears every badge and returns the server count',
        () async {
      final repository = _FakeRepository([
        _notification('n-1'),
        _notification('n-2'),
        _notification('n-3', read: true),
      ]);
      final controller = NotificationsController(repository);
      await controller.refresh();

      final marked = await controller.markAllRead();

      expect(marked, 2);
      expect(controller.state.unreadCount, 0);
      expect(controller.state.canMarkAllRead, isFalse);
    });

    test('mark all read rolls back when the call fails', () async {
      final repository = _FakeRepository([_notification('n-1')])
        ..failMarkAll = true;
      final controller = NotificationsController(repository);
      await controller.refresh();

      final marked = await controller.markAllRead();

      expect(marked, isNull);
      expect(controller.state.unreadCount, 1);
      expect(controller.state.items.single.read, isFalse);
    });

    test('stores a list failure for the error state', () async {
      final repository = _FakeRepository([])
        ..failListWith = const NetworkFailure();
      final controller = NotificationsController(repository);

      await controller.refresh();

      expect(controller.state.error, isA<NetworkFailure>());
      expect(controller.state.hasLoaded, isFalse);
    });
  });
}

class _GoneRepository implements NotificationsRepository {
  _GoneRepository(this.items);

  List<AppNotification> items;
  int listCalls = 0;

  @override
  Future<List<AppNotification>> listMine() async {
    listCalls++;
    // The first load shows the item; the post-404 refresh no longer does.
    if (listCalls > 1) return const [];
    return items;
  }

  @override
  Future<void> markRead(String notificationId) async {
    throw const NotFoundFailure();
  }

  @override
  Future<int> markAllRead() async => 0;
}
