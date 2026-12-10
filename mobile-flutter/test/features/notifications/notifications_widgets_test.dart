import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/notifications/domain/entities/app_notification.dart';
import 'package:tailorfit_mobile/features/notifications/domain/repositories/notifications_repository.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/pages/notifications_page.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_provider.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/widgets/notification_bell_button.dart';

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

class _FakeNotificationsRepository implements NotificationsRepository {
  _FakeNotificationsRepository(this.items);

  List<AppNotification> items;
  final List<String> markedIds = [];
  Object? failListWith;

  @override
  Future<List<AppNotification>> listMine() async {
    if (failListWith != null) throw failListWith!;
    return items;
  }

  @override
  Future<void> markRead(String notificationId) async {
    markedIds.add(notificationId);
    items = [
      for (final item in items)
        item.id == notificationId ? item.copyWith(read: true) : item,
    ];
  }

  @override
  Future<int> markAllRead() async {
    final unread = items.where((item) => !item.read).length;
    items = [for (final item in items) item.copyWith(read: true)];
    return unread;
  }
}

Future<ProviderContainer> _loadedContainer(
  _FakeNotificationsRepository repository,
) async {
  final container = ProviderContainer(
    overrides: [
      notificationsRepositoryProvider.overrideWithValue(repository),
    ],
  );
  await container.read(notificationsControllerProvider.notifier).refresh();
  return container;
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('NotificationBellButton badge', () {
    testWidgets('is hidden with no unread notifications', (tester) async {
      final container = await _loadedContainer(_FakeNotificationsRepository([]));
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(
            home: Scaffold(
              body: Center(child: NotificationBellButton()),
            ),
          ),
        ),
      );

      expect(find.byKey(const Key('notification_bell_button')), findsOneWidget);
      expect(find.byKey(const Key('notification_badge')), findsNothing);
    });

    testWidgets('shows the unread count up to 9', (tester) async {
      final container = await _loadedContainer(
        _FakeNotificationsRepository([
          _notification('n-1'),
          _notification('n-2'),
          _notification('n-3', read: true),
        ]),
      );
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(
            home: Scaffold(body: NotificationBellButton()),
          ),
        ),
      );

      expect(find.byKey(const Key('notification_badge')), findsOneWidget);
      expect(find.text('2'), findsOneWidget);
    });

    testWidgets('shows 9+ above nine unread', (tester) async {
      final container = await _loadedContainer(
        _FakeNotificationsRepository([
          for (var i = 0; i < 10; i++) _notification('n-$i'),
        ]),
      );
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(
            home: Scaffold(body: NotificationBellButton()),
          ),
        ),
      );

      expect(find.text('9+'), findsOneWidget);
    });
  });

  testWidgets('tapping the bell opens the notification centre',
      (tester) async {
    final container = await _loadedContainer(
      _FakeNotificationsRepository([_notification('n-1')]),
    );
    addTearDown(container.dispose);
    final router = GoRouter(
      initialLocation: '/home',
      routes: [
        GoRoute(
          path: '/home',
          builder: (_, __) => const Scaffold(
            body: Center(child: NotificationBellButton()),
          ),
        ),
        GoRoute(
          path: '/notifications',
          builder: (_, __) => const NotificationsPage(),
        ),
      ],
    );
    addTearDown(router.dispose);

    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp.router(routerConfig: router),
      ),
    );

    await tester.tap(find.byKey(const Key('notification_bell_button')));
    await tester.pumpAndSettle();

    expect(find.byType(NotificationsPage), findsOneWidget);
  });

  group('NotificationsPage', () {
    testWidgets('tapping an item marks it read and expands its body',
        (tester) async {
      final repository = _FakeNotificationsRepository([_notification('n-1')]);
      final container = await _loadedContainer(repository);
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(home: NotificationsPage()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text('Order update'));
      await tester.pumpAndSettle();

      expect(repository.markedIds, ['n-1']);
      expect(container.read(notificationsControllerProvider).unreadCount, 0);
      final body = tester.widget<Text>(find.text('Body for n-1'));
      expect(body.maxLines, isNull);
    });

    testWidgets('mark all as read clears the unread badge', (tester) async {
      final repository = _FakeNotificationsRepository([
        _notification('n-1'),
        _notification('n-2', title: 'Payout sent'),
      ]);
      final container = await _loadedContainer(repository);
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: MaterialApp(
            home: Scaffold(
              appBar: AppBar(actions: const [NotificationBellButton()]),
              body: const NotificationsPage(),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('notification_badge')), findsOneWidget);
      expect(find.text('2'), findsOneWidget);

      await tester.tap(find.byKey(const Key('mark_all_read_button')));
      await tester.pumpAndSettle();

      final state = container.read(notificationsControllerProvider);
      expect(state.unreadCount, 0);
      expect(state.canMarkAllRead, isFalse);
      expect(find.byKey(const Key('notification_badge')), findsNothing);
    });

    testWidgets('shows the empty state when there are no notifications',
        (tester) async {
      final container = await _loadedContainer(_FakeNotificationsRepository([]));
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(home: NotificationsPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text("You're all caught up"), findsOneWidget);
    });

    testWidgets('shows the offline state when the list cannot load',
        (tester) async {
      final repository = _FakeNotificationsRepository([])
        ..failListWith = const NetworkFailure();
      final container = ProviderContainer(
        overrides: [
          notificationsRepositoryProvider.overrideWithValue(repository),
        ],
      );
      addTearDown(container.dispose);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(home: NotificationsPage()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('You appear to be offline'), findsOneWidget);
    });
  });
}
