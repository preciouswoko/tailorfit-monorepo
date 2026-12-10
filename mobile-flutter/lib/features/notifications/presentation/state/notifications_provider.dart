import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/notifications_remote_datasource.dart';
import '../../data/repositories/notifications_repository_impl.dart';
import '../../domain/entities/app_notification.dart';
import '../../domain/repositories/notifications_repository.dart';

final notificationsRepositoryProvider = Provider<NotificationsRepository>(
  (ref) => NotificationsRepositoryImpl(
    NotificationsRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

/// Outcome of tapping a notification, so the page knows whether to show a snackbar.
enum MarkReadOutcome {
  marked,
  gone,
  failed,
}

class NotificationsState {
  final List<AppNotification> items;
  final bool isLoading;
  final bool hasLoaded;
  final Object? error;

  const NotificationsState({
    this.items = const [],
    this.isLoading = false,
    this.hasLoaded = false,
    this.error,
  });

  int get unreadCount => items.where((item) => !item.read).length;

  bool get canMarkAllRead => unreadCount > 0;

  NotificationsState copyWith({
    List<AppNotification>? items,
    bool? isLoading,
    bool? hasLoaded,
    Object? error,
    bool clearError = false,
  }) {
    return NotificationsState(
      items: items ?? this.items,
      isLoading: isLoading ?? this.isLoading,
      hasLoaded: hasLoaded ?? this.hasLoaded,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class NotificationsController extends StateNotifier<NotificationsState> {
  /// The API returns the newest 50 notifications.
  static const int pageSize = 50;

  final NotificationsRepository _repository;

  NotificationsController(this._repository)
      : super(const NotificationsState());

  /// Reloads the list. [silent] keeps the current items visible while refreshing
  /// (used for pull-to-refresh, resume and live SignalR events).
  Future<void> refresh({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final items = await _repository.listMine();
      state = NotificationsState(items: items, hasLoaded: true);
    } on AppFailure catch (failure) {
      state = state.copyWith(isLoading: false, error: failure);
    } catch (error) {
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  /// Marks one notification read optimistically and rolls the item back if the call fails.
  Future<MarkReadOutcome> markRead(String notificationId) async {
    final matches =
        state.items.where((item) => item.id == notificationId).toList();
    if (matches.isEmpty) return MarkReadOutcome.gone;

    final target = matches.first;
    if (target.read) return MarkReadOutcome.marked;

    final previous = state.items;
    state = state.copyWith(items: _withRead(previous, notificationId));

    try {
      await _repository.markRead(notificationId);
      return MarkReadOutcome.marked;
    } on NotFoundFailure {
      // The notification is no longer visible to this user; drop it.
      await refresh(silent: true);
      return MarkReadOutcome.gone;
    } on AppFailure {
      state = state.copyWith(items: previous);
      return MarkReadOutcome.failed;
    }
  }

  /// Marks everything read optimistically. Returns the server count, or null on failure.
  Future<int?> markAllRead() async {
    if (state.unreadCount == 0) return 0;

    final previous = state.items;
    state = state.copyWith(
      items: [for (final item in previous) item.copyWith(read: true)],
    );

    try {
      return await _repository.markAllRead();
    } on AppFailure {
      state = state.copyWith(items: previous);
      return null;
    }
  }

  /// Drops everything when the user signs out.
  void clear() => state = const NotificationsState();

  static List<AppNotification> _withRead(
    List<AppNotification> items,
    String notificationId,
  ) =>
      [
        for (final item in items)
          item.id == notificationId ? item.copyWith(read: true) : item,
      ];
}

final notificationsControllerProvider =
    StateNotifierProvider<NotificationsController, NotificationsState>((ref) {
  return NotificationsController(ref.watch(notificationsRepositoryProvider));
});
