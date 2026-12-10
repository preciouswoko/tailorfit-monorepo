import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/services/realtime_notification_service.dart';
import '../../../notifications/presentation/state/notifications_realtime.dart';
import '../../data/datasources/tailor_orders_remote_datasource.dart';
import '../../data/models/tailor_order_models.dart';
import '../../data/repositories/tailor_orders_repository_impl.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../../domain/repositories/tailor_orders_repository.dart';

final tailorOrdersRepositoryProvider = Provider<TailorOrdersRepository>((ref) {
  return TailorOrdersRepositoryImpl(
    TailorOrdersRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

class OrderGroupBucket {
  final List<OrderSummary> items;
  final int page;
  final int total;
  final bool hasLoaded;
  final bool isLoading;
  final bool isLoadingMore;
  final Object? error;

  const OrderGroupBucket({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasLoaded = false,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.error,
  });

  bool get hasMore => items.length < total;

  OrderGroupBucket copyWith({
    List<OrderSummary>? items,
    int? page,
    int? total,
    bool? hasLoaded,
    bool? isLoading,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
  }) {
    return OrderGroupBucket(
      items: items ?? this.items,
      page: page ?? this.page,
      total: total ?? this.total,
      hasLoaded: hasLoaded ?? this.hasLoaded,
      isLoading: isLoading ?? this.isLoading,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class TailorOrdersQueueState {
  final TailorOrderSegment activeSegment;
  final Map<OrderGroup, OrderGroupBucket> buckets;

  const TailorOrdersQueueState({
    this.activeSegment = TailorOrderSegment.newOrders,
    this.buckets = const {
      OrderGroup.inProgress: OrderGroupBucket(),
      OrderGroup.completed: OrderGroupBucket(),
      OrderGroup.cancelled: OrderGroupBucket(),
    },
  });

  OrderGroup get activeGroup => switch (activeSegment) {
        TailorOrderSegment.newOrders ||
        TailorOrderSegment.inProgress =>
          OrderGroup.inProgress,
        TailorOrderSegment.completed => OrderGroup.completed,
        TailorOrderSegment.cancelled => OrderGroup.cancelled,
      };

  OrderGroupBucket get _activeBucket =>
      buckets[activeGroup] ?? const OrderGroupBucket();

  List<OrderSummary> get newOrders =>
      (buckets[OrderGroup.inProgress]?.items ?? const [])
          .where((o) => o.status == OrderStatus.placed)
          .toList();

  List<OrderSummary> get activeInProgressOrders =>
      (buckets[OrderGroup.inProgress]?.items ?? const [])
          .where((o) => o.status != OrderStatus.placed)
          .toList();

  List<OrderSummary> get visibleItems => switch (activeSegment) {
        TailorOrderSegment.newOrders => newOrders,
        TailorOrderSegment.inProgress => activeInProgressOrders,
        TailorOrderSegment.completed =>
          buckets[OrderGroup.completed]?.items ?? const [],
        TailorOrderSegment.cancelled =>
          buckets[OrderGroup.cancelled]?.items ?? const [],
      };

  int get newCount => newOrders.length;
  bool get hasLoaded => _activeBucket.hasLoaded;
  bool get isLoading => _activeBucket.isLoading;
  bool get isLoadingMore => _activeBucket.isLoadingMore;
  bool get hasMore => _activeBucket.hasMore;
  Object? get error => _activeBucket.error;

  TailorOrdersQueueState copyWith({
    TailorOrderSegment? activeSegment,
    Map<OrderGroup, OrderGroupBucket>? buckets,
  }) {
    return TailorOrdersQueueState(
      activeSegment: activeSegment ?? this.activeSegment,
      buckets: buckets ?? this.buckets,
    );
  }
}

class TailorOrdersQueueController
    extends StateNotifier<TailorOrdersQueueState> {
  static const int pageSize = 20;

  final TailorOrdersRepository _repository;

  TailorOrdersQueueController(this._repository)
      : super(const TailorOrdersQueueState()) {
    unawaited(loadGroup(OrderGroup.inProgress));
  }

  Future<void> selectSegment(
    TailorOrderSegment segment, {
    bool forceRefresh = false,
  }) async {
    state = state.copyWith(activeSegment: segment);
    final group = state.activeGroup;
    final bucket = state.buckets[group] ?? const OrderGroupBucket();
    if (forceRefresh || !bucket.hasLoaded) {
      await loadGroup(group, silent: bucket.hasLoaded);
    }
  }

  Future<void> refresh({bool silent = false}) async {
    await loadGroup(state.activeGroup, silent: silent);
    if (state.activeGroup != OrderGroup.inProgress) {
      unawaited(loadGroup(OrderGroup.inProgress, silent: true));
    }
  }

  Future<void> loadGroup(OrderGroup group, {bool silent = false}) async {
    final current = state.buckets[group] ?? const OrderGroupBucket();
    if (!silent) {
      _updateBucket(
        group,
        current.copyWith(isLoading: true, clearError: true),
      );
    }
    try {
      final page = await _repository.listMyOrders(
        group: group,
        page: 1,
        pageSize: pageSize,
      );
      if (!mounted) return;
      _updateBucket(
        group,
        OrderGroupBucket(
          items: page.items,
          page: page.page,
          total: page.total,
          hasLoaded: true,
        ),
      );
    } catch (error) {
      if (!mounted) return;
      _updateBucket(
        group,
        current.copyWith(isLoading: false, error: error),
      );
    }
  }

  Future<void> loadMore() async {
    final group = state.activeGroup;
    final bucket = state.buckets[group] ?? const OrderGroupBucket();
    if (!bucket.hasLoaded ||
        bucket.isLoading ||
        bucket.isLoadingMore ||
        !bucket.hasMore) {
      return;
    }

    _updateBucket(group, bucket.copyWith(isLoadingMore: true));
    try {
      final nextPage = await _repository.listMyOrders(
        group: group,
        page: bucket.page + 1,
        pageSize: pageSize,
      );
      if (!mounted) return;
      final existingIds = bucket.items.map((e) => e.orderId).toSet();
      final merged = [
        ...bucket.items,
        for (final item in nextPage.items)
          if (!existingIds.contains(item.orderId)) item,
      ];
      _updateBucket(
        group,
        bucket.copyWith(
          items: merged,
          page: nextPage.page,
          total: nextPage.total,
          isLoadingMore: false,
          clearError: true,
        ),
      );
    } catch (error) {
      if (!mounted) return;
      _updateBucket(
        group,
        bucket.copyWith(isLoadingMore: false, error: error),
      );
    }
  }

  void _updateBucket(OrderGroup group, OrderGroupBucket bucket) {
    final updated = Map<OrderGroup, OrderGroupBucket>.from(state.buckets);
    updated[group] = bucket;
    state = state.copyWith(buckets: updated);
  }
}

final tailorOrdersQueueControllerProvider =
    StateNotifierProvider<TailorOrdersQueueController, TailorOrdersQueueState>(
  (ref) =>
      TailorOrdersQueueController(ref.watch(tailorOrdersRepositoryProvider)),
);

class TailorOrderDetailState {
  final OrderDetail? detail;
  final OrderTimeline? timeline;
  final OrderTracking? tracking;
  final bool isLoading;
  final bool isSubmittingTransition;
  final Object? error;

  const TailorOrderDetailState({
    this.detail,
    this.timeline,
    this.tracking,
    this.isLoading = true,
    this.isSubmittingTransition = false,
    this.error,
  });

  TailorOrderDetailState copyWith({
    OrderDetail? detail,
    OrderTimeline? timeline,
    OrderTracking? tracking,
    bool? isLoading,
    bool? isSubmittingTransition,
    Object? error,
    bool clearError = false,
  }) {
    return TailorOrderDetailState(
      detail: detail ?? this.detail,
      timeline: timeline ?? this.timeline,
      tracking: tracking ?? this.tracking,
      isLoading: isLoading ?? this.isLoading,
      isSubmittingTransition:
          isSubmittingTransition ?? this.isSubmittingTransition,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class TailorOrderDetailController
    extends StateNotifier<TailorOrderDetailState> {
  static const Duration trackingPollInterval = Duration(seconds: 30);

  final String orderId;
  final TailorOrdersRepository _repository;
  final RealtimeNotificationService _realtime;
  StreamSubscription<Map<String, dynamic>>? _tripLocationSub;
  Timer? _trackingTimer;

  TailorOrderDetailController({
    required this.orderId,
    required TailorOrdersRepository repository,
    required RealtimeNotificationService realtime,
  })  : _repository = repository,
        _realtime = realtime,
        super(const TailorOrderDetailState()) {
    unawaited(load());
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final results = await Future.wait<Object>([
        _repository.getOrderDetail(orderId),
        _repository.getOrderTimeline(orderId),
      ]);
      if (!mounted) return;
      final detail = results[0] as OrderDetail;
      final timeline = results[1] as OrderTimeline;
      state = state.copyWith(
        detail: detail.withTimeline(timeline),
        timeline: timeline,
        isLoading: false,
        clearError: true,
      );

      if (detail.deliveryMethod == DeliveryMethod.delivery) {
        _ensureLiveTrackingBound();
        await refreshTracking();
      } else {
        _stopLiveTracking();
      }
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  void _ensureLiveTrackingBound() {
    _tripLocationSub ??= _realtime.onEvent('TripLocation').listen((payload) {
      if (!mounted) return;
      final event = TailorOrderModels.parseTripLocationEvent(payload);
      if (event == null || event.orderId != orderId) return;
      final currentTracking = state.tracking;
      if (currentTracking == null) return;
      state = state.copyWith(
        tracking: currentTracking.applyLocationEvent(event),
      );
    });
    _trackingTimer ??= Timer.periodic(
      trackingPollInterval,
      (_) => unawaited(refreshTracking()),
    );
  }

  void _stopLiveTracking() {
    _tripLocationSub?.cancel();
    _tripLocationSub = null;
    _trackingTimer?.cancel();
    _trackingTimer = null;
  }

  Future<void> refreshTracking() async {
    if (state.detail?.deliveryMethod != DeliveryMethod.delivery) return;
    try {
      final tracking = await _repository.getOrderTracking(orderId);
      if (!mounted) return;
      state = state.copyWith(tracking: tracking);
    } catch (_) {
      // Tracking may not have active trips yet; keep existing order detail visible.
    }
  }

  Future<OrderTimeline> applyTransition(OrderTransitionRequest request) async {
    state = state.copyWith(isSubmittingTransition: true);
    try {
      final updated = await _repository.transitionOrder(
        orderId: orderId,
        request: request,
      );
      if (!mounted) return updated;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingTransition: false,
      );
      if (state.detail?.deliveryMethod == DeliveryMethod.delivery) {
        unawaited(refreshTracking());
      }
      return updated;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSubmittingTransition: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmittingTransition: false);
      }
      rethrow;
    }
  }

  @override
  void dispose() {
    _stopLiveTracking();
    super.dispose();
  }
}

final tailorOrderDetailControllerProvider = StateNotifierProvider.autoDispose
    .family<TailorOrderDetailController, TailorOrderDetailState, String>(
  (ref, orderId) => TailorOrderDetailController(
    orderId: orderId,
    repository: ref.watch(tailorOrdersRepositoryProvider),
    realtime: ref.watch(realtimeNotificationServiceProvider),
  ),
);
