import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/services/camera_photo_picker.dart';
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
  final OrderGroupBucket newOrdersBucket;
  final Map<OrderGroup, OrderGroupBucket> buckets;

  const TailorOrdersQueueState({
    this.activeSegment = TailorOrderSegment.newOrders,
    this.newOrdersBucket = const OrderGroupBucket(),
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
      activeSegment == TailorOrderSegment.newOrders
          ? newOrdersBucket
          : (buckets[activeGroup] ?? const OrderGroupBucket());

  List<OrderSummary> get newOrders => newOrdersBucket.items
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
    OrderGroupBucket? newOrdersBucket,
    Map<OrderGroup, OrderGroupBucket>? buckets,
  }) {
    return TailorOrdersQueueState(
      activeSegment: activeSegment ?? this.activeSegment,
      newOrdersBucket: newOrdersBucket ?? this.newOrdersBucket,
      buckets: buckets ?? this.buckets,
    );
  }
}

class TailorOrdersQueueController
    extends StateNotifier<TailorOrdersQueueState> {
  static const int pageSize = 20;
  static const int newOrdersPageSize = 50;

  final TailorOrdersRepository _repository;
  bool _isLoadingNewOrders = false;

  TailorOrdersQueueController(this._repository)
      : super(const TailorOrdersQueueState()) {
    unawaited(loadNewOrders());
  }

  Future<void> selectSegment(
    TailorOrderSegment segment, {
    bool forceRefresh = false,
  }) async {
    state = state.copyWith(activeSegment: segment);
    if (segment == TailorOrderSegment.newOrders) {
      final bucket = state.newOrdersBucket;
      if (forceRefresh || !bucket.hasLoaded) {
        await loadNewOrders(silent: bucket.hasLoaded);
      }
      return;
    }
    final group = state.activeGroup;
    final bucket = state.buckets[group] ?? const OrderGroupBucket();
    if (forceRefresh || !bucket.hasLoaded) {
      await loadGroup(group, silent: bucket.hasLoaded);
    }
  }

  Future<void> refresh({bool silent = false}) async {
    if (state.activeSegment == TailorOrderSegment.newOrders) {
      await loadNewOrders(silent: silent);
      return;
    }
    await loadGroup(state.activeGroup, silent: silent);
    unawaited(loadNewOrders(silent: true));
  }

  Future<void> loadNewOrders({bool silent = false}) async {
    if (_isLoadingNewOrders) return;
    _isLoadingNewOrders = true;
    final current = state.newOrdersBucket;
    if (!silent) {
      state = state.copyWith(
        newOrdersBucket: current.copyWith(isLoading: true, clearError: true),
      );
    }
    final merged = <OrderSummary>[];
    final seenIds = <String>{};
    var pageNumber = 0;
    var total = 0;
    try {
      while (true) {
        final next = await _repository.listMyOrders(
          group: OrderGroup.inProgress,
          page: pageNumber + 1,
          pageSize: newOrdersPageSize,
        );
        if (!mounted) return;
        pageNumber = next.page;
        total = next.total;
        var added = 0;
        for (final item in next.items) {
          if (seenIds.add(item.orderId)) {
            merged.add(item);
            added++;
          }
        }
        if (merged.length >= total || next.items.isEmpty || added == 0) {
          break;
        }
      }
      state = state.copyWith(
        newOrdersBucket: OrderGroupBucket(
          items: merged,
          page: pageNumber,
          total: total,
          hasLoaded: true,
        ),
      );
    } catch (error) {
      if (!mounted) return;
      if (merged.isNotEmpty) {
        state = state.copyWith(
          newOrdersBucket: OrderGroupBucket(
            items: merged,
            page: pageNumber,
            total: total,
            hasLoaded: true,
            error: error,
          ),
        );
      } else {
        state = state.copyWith(
          newOrdersBucket: current.copyWith(isLoading: false, error: error),
        );
      }
    } finally {
      _isLoadingNewOrders = false;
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
    if (state.activeSegment == TailorOrderSegment.newOrders) {
      await _loadMoreNewOrders();
      return;
    }

    final group = state.activeGroup;
    final bucket = state.buckets[group] ?? const OrderGroupBucket();
    if (!bucket.hasLoaded ||
        bucket.isLoading ||
        bucket.isLoadingMore ||
        !bucket.hasMore) {
      return;
    }

    _updateBucket(group, bucket.copyWith(isLoadingMore: true));
    final existingIds = bucket.items.map((e) => e.orderId).toSet();
    final merged = List<OrderSummary>.from(bucket.items);
    var pageNumber = bucket.page;
    var total = bucket.total;
    try {
      while (true) {
        final nextPage = await _repository.listMyOrders(
          group: group,
          page: pageNumber + 1,
          pageSize: pageSize,
        );
        if (!mounted) return;
        pageNumber = nextPage.page;
        total = nextPage.total;
        var added = 0;
        var addedVisible = 0;
        for (final item in nextPage.items) {
          if (existingIds.add(item.orderId)) {
            merged.add(item);
            added++;
            if (group != OrderGroup.inProgress ||
                item.status != OrderStatus.placed) {
              addedVisible++;
            }
          }
        }
        final hasMore =
            merged.length < total && nextPage.items.isNotEmpty && added > 0;
        if (!hasMore || addedVisible > 0) {
          break;
        }
      }
      _updateBucket(
        group,
        bucket.copyWith(
          items: merged,
          page: pageNumber,
          total: total,
          isLoadingMore: false,
          clearError: true,
        ),
      );
    } catch (error) {
      if (!mounted) return;
      _updateBucket(
        group,
        bucket.copyWith(
          items: merged,
          page: pageNumber,
          total: total,
          isLoadingMore: false,
          error: error,
        ),
      );
    }
  }

  Future<void> _loadMoreNewOrders() async {
    final bucket = state.newOrdersBucket;
    if (!bucket.hasLoaded ||
        bucket.isLoading ||
        bucket.isLoadingMore ||
        !bucket.hasMore) {
      return;
    }

    state = state.copyWith(
      newOrdersBucket: bucket.copyWith(isLoadingMore: true),
    );
    final existingIds = bucket.items.map((e) => e.orderId).toSet();
    final merged = List<OrderSummary>.from(bucket.items);
    var pageNumber = bucket.page;
    var total = bucket.total;
    try {
      while (true) {
        final nextPage = await _repository.listMyOrders(
          group: OrderGroup.inProgress,
          page: pageNumber + 1,
          pageSize: newOrdersPageSize,
        );
        if (!mounted) return;
        pageNumber = nextPage.page;
        total = nextPage.total;
        var added = 0;
        for (final item in nextPage.items) {
          if (existingIds.add(item.orderId)) {
            merged.add(item);
            added++;
          }
        }
        if (merged.length >= total || nextPage.items.isEmpty || added == 0) {
          break;
        }
      }
      state = state.copyWith(
        newOrdersBucket: bucket.copyWith(
          items: merged,
          page: pageNumber,
          total: total,
          isLoadingMore: false,
          clearError: true,
        ),
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(
        newOrdersBucket: bucket.copyWith(
          items: merged,
          page: pageNumber,
          total: total,
          isLoadingMore: false,
          error: error,
        ),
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
  final Duration _pollInterval;
  StreamSubscription<Map<String, dynamic>>? _tripLocationSub;
  Timer? _trackingTimer;

  TailorOrderDetailController({
    required this.orderId,
    required TailorOrdersRepository repository,
    required RealtimeNotificationService realtime,
    Duration pollInterval = trackingPollInterval,
  })  : _repository = repository,
        _realtime = realtime,
        _pollInterval = pollInterval,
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

      if (detail.deliveryMethod == DeliveryMethod.delivery &&
          !_isTerminalOrder) {
        _ensureRealtimeBound();
        await refreshTracking();
      } else {
        _stopLiveTracking();
      }
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  bool get _isTerminalOrder {
    final status = state.detail?.status;
    if (status == OrderStatus.completed) return true;
    if (status == OrderStatus.cancelled) {
      final exceptions = state.detail?.exceptions;
      return exceptions?.cancelledForLateTailor != true &&
          exceptions?.fabricReturn == null;
    }
    return false;
  }

  bool get _shouldPollTracking {
    if (state.detail?.deliveryMethod != DeliveryMethod.delivery) return false;
    if (_isTerminalOrder) return false;
    final tracking = state.tracking;
    if (tracking?.hasActiveTrip == true) return true;
    final effectiveStatus =
        OrderStatus.tryFromApi(tracking?.orderStatus) ?? state.detail?.status;
    return effectiveStatus == OrderStatus.materialPickup ||
        effectiveStatus == OrderStatus.readyForPickup ||
        effectiveStatus == OrderStatus.outForDelivery ||
        effectiveStatus == OrderStatus.rework;
  }

  void _ensureRealtimeBound() {
    _tripLocationSub ??= _realtime.onEvent('TripLocation').listen((payload) {
      if (!mounted) return;
      final event = TailorOrderModels.parseTripLocationEvent(payload);
      if (event == null || event.orderId != orderId) return;
      final currentTracking = state.tracking;
      if (currentTracking == null) {
        unawaited(refreshTracking());
        return;
      }
      var foundTrip = false;
      TripStage? previousStage;
      for (final trip in currentTracking.trips) {
        if (trip.tripId == event.tripId) {
          foundTrip = true;
          previousStage = trip.stage;
          break;
        }
      }
      if (!foundTrip) {
        unawaited(refreshTracking());
        return;
      }
      final updated = currentTracking.applyLocationEvent(event);
      state = state.copyWith(tracking: updated);
      _syncTrackingTimer();
      final nextStage = TripStage.fromApi(event.stage);
      if (previousStage != null && previousStage != nextStage) {
        unawaited(refreshTracking());
      }
    });
  }

  void _syncTrackingTimer() {
    if (_shouldPollTracking) {
      _trackingTimer ??= Timer.periodic(
        _pollInterval,
        (_) => unawaited(refreshTracking()),
      );
    } else {
      _stopTrackingTimer();
    }
  }

  void _stopTrackingTimer() {
    _trackingTimer?.cancel();
    _trackingTimer = null;
  }

  void _stopLiveTracking() {
    _tripLocationSub?.cancel();
    _tripLocationSub = null;
    _stopTrackingTimer();
  }

  Future<void> refreshTracking() async {
    if (state.detail?.deliveryMethod != DeliveryMethod.delivery ||
        _isTerminalOrder) {
      _stopLiveTracking();
      return;
    }
    try {
      final tracking = await _repository.getOrderTracking(orderId);
      if (!mounted) return;
      state = state.copyWith(tracking: tracking);
      _syncTrackingTimer();
    } catch (_) {
      // Tracking may not have active trips yet; keep existing order detail visible.
      if (mounted) {
        _syncTrackingTimer();
      }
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
      if (state.detail?.deliveryMethod == DeliveryMethod.delivery &&
          !_isTerminalOrder) {
        _ensureRealtimeBound();
        unawaited(refreshTracking());
      } else {
        _stopLiveTracking();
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

  /// Marks the garment ready with the tailor's photo of it. Where photo storage
  /// isn't set up the server asks for none, so the order can still move.
  Future<OrderTimeline> markReady(PickedPhoto photo) async {
    String? photoKey;
    try {
      photoKey = await _repository.uploadPhoto(
        orderId: orderId,
        kind: OrderPhotoKind.ready,
        bytes: photo.bytes,
        contentType: photo.contentType,
      );
    } on ServerFailure catch (failure) {
      if (failure.statusCode != 503) rethrow;
    }
    return applyTransition(
      OrderTransitionRequest(
        to: OrderStatus.readyForPickup,
        photoKey: photoKey,
      ),
    );
  }

  /// Shows the state of the customer's fabric before a rider takes it home.
  Future<OrderTimeline> addFabricReturnPhoto(PickedPhoto photo) async {
    final photoKey = await _repository.uploadPhoto(
      orderId: orderId,
      kind: OrderPhotoKind.fabricReturn,
      bytes: photo.bytes,
      contentType: photo.contentType,
    );
    final updated = await _repository.addFabricReturnPhoto(
      orderId: orderId,
      photoKey: photoKey,
    );
    if (mounted) {
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
      );
    }
    return updated;
  }

  Future<OrderTimeline> requestExtension({
    required DateTime newCompletionDate,
    required String reason,
  }) async {
    state = state.copyWith(isSubmittingTransition: true);
    try {
      final updated = await _repository.requestExtension(
        orderId: orderId,
        newCompletionDate: newCompletionDate,
        reason: reason,
      );
      if (!mounted) return updated;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingTransition: false,
      );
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

  Future<OrderClaimResult> fileClaim(OrderClaimRequest request) async {
    state = state.copyWith(isSubmittingTransition: true);
    try {
      final result = await _repository.fileClaim(
        orderId: orderId,
        request: request,
      );
      if (!mounted) return result;
      state = state.copyWith(isSubmittingTransition: false);
      await load(silent: true);
      return result;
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
