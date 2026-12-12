import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import 'customer_order_providers.dart';

enum CustomerOrderSegment {
  active,
  completed,
  cancelled;

  String get label => switch (this) {
        CustomerOrderSegment.active => 'Active',
        CustomerOrderSegment.completed => 'Completed',
        CustomerOrderSegment.cancelled => 'Cancelled',
      };

  String get queryValue => switch (this) {
        CustomerOrderSegment.active => 'active',
        CustomerOrderSegment.completed => 'completed',
        CustomerOrderSegment.cancelled => 'cancelled',
      };

  OrderGroup get orderGroup => switch (this) {
        CustomerOrderSegment.active => OrderGroup.inProgress,
        CustomerOrderSegment.completed => OrderGroup.completed,
        CustomerOrderSegment.cancelled => OrderGroup.cancelled,
      };
}

class CustomerOrdersBucket {
  final List<OrderSummary> items;
  final int page;
  final int total;
  final bool hasLoaded;
  final bool isLoading;
  final bool isLoadingMore;
  final Object? error;

  const CustomerOrdersBucket({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasLoaded = false,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.error,
  });

  bool get hasMore => items.length < total;

  CustomerOrdersBucket copyWith({
    List<OrderSummary>? items,
    int? page,
    int? total,
    bool? hasLoaded,
    bool? isLoading,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
  }) {
    return CustomerOrdersBucket(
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

class CustomerOrdersListState {
  final CustomerOrderSegment activeSegment;
  final Map<OrderGroup, CustomerOrdersBucket> buckets;

  const CustomerOrdersListState({
    this.activeSegment = CustomerOrderSegment.active,
    this.buckets = const {
      OrderGroup.inProgress: CustomerOrdersBucket(),
      OrderGroup.completed: CustomerOrdersBucket(),
      OrderGroup.cancelled: CustomerOrdersBucket(),
    },
  });

  OrderGroup get activeGroup => activeSegment.orderGroup;

  CustomerOrdersBucket get activeBucket =>
      buckets[activeGroup] ?? const CustomerOrdersBucket();

  List<OrderSummary> get visibleItems => activeBucket.items;
  bool get hasLoaded => activeBucket.hasLoaded;
  bool get isLoading => activeBucket.isLoading;
  bool get isLoadingMore => activeBucket.isLoadingMore;
  bool get hasMore => activeBucket.hasMore;
  Object? get error => activeBucket.error;

  CustomerOrdersListState copyWith({
    CustomerOrderSegment? activeSegment,
    Map<OrderGroup, CustomerOrdersBucket>? buckets,
  }) {
    return CustomerOrdersListState(
      activeSegment: activeSegment ?? this.activeSegment,
      buckets: buckets ?? this.buckets,
    );
  }
}

class CustomerOrdersListController
    extends StateNotifier<CustomerOrdersListState> {
  static const int pageSize = 20;

  final CustomerOrdersRepository _repository;

  CustomerOrdersListController(this._repository)
      : super(const CustomerOrdersListState()) {
    unawaited(loadGroup(OrderGroup.inProgress));
  }

  Future<void> selectSegment(
    CustomerOrderSegment segment, {
    bool forceRefresh = false,
  }) async {
    state = state.copyWith(activeSegment: segment);
    final group = segment.orderGroup;
    final bucket = state.buckets[group] ?? const CustomerOrdersBucket();
    if (forceRefresh || !bucket.hasLoaded) {
      await loadGroup(group, silent: bucket.hasLoaded);
    }
  }

  Future<void> refresh({bool silent = false}) async {
    await loadGroup(state.activeGroup, silent: silent);
  }

  Future<void> loadGroup(OrderGroup group, {bool silent = false}) async {
    final current = state.buckets[group] ?? const CustomerOrdersBucket();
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
        CustomerOrdersBucket(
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
    final bucket = state.buckets[group] ?? const CustomerOrdersBucket();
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
      final existingIds = bucket.items.map((item) => item.orderId).toSet();
      final merged = List<OrderSummary>.from(bucket.items);
      for (final item in nextPage.items) {
        if (existingIds.add(item.orderId)) {
          merged.add(item);
        }
      }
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

  void _updateBucket(OrderGroup group, CustomerOrdersBucket bucket) {
    final updated = Map<OrderGroup, CustomerOrdersBucket>.from(state.buckets);
    updated[group] = bucket;
    state = state.copyWith(buckets: updated);
  }
}

final customerOrdersListControllerProvider = StateNotifierProvider<
    CustomerOrdersListController, CustomerOrdersListState>(
  (ref) => CustomerOrdersListController(
    ref.watch(customerOrdersRepositoryProvider),
  ),
);
