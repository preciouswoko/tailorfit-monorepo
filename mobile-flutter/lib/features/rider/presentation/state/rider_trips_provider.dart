import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/repositories/rider_repository.dart';
import 'rider_profile_provider.dart';

class RiderTripsBucket {
  final List<RiderTrip> items;
  final int page;
  final int total;
  final bool hasLoaded;
  final bool isLoading;
  final bool isLoadingMore;
  final Object? error;

  const RiderTripsBucket({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasLoaded = false,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.error,
  });

  bool get hasMore => items.length < total;

  RiderTripsBucket copyWith({
    List<RiderTrip>? items,
    int? page,
    int? total,
    bool? hasLoaded,
    bool? isLoading,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
  }) {
    return RiderTripsBucket(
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

class RiderTripsListState {
  final RiderTripGroup activeGroup;
  final Map<RiderTripGroup, RiderTripsBucket> buckets;

  const RiderTripsListState({
    this.activeGroup = RiderTripGroup.active,
    this.buckets = const {
      RiderTripGroup.active: RiderTripsBucket(),
      RiderTripGroup.completed: RiderTripsBucket(),
      RiderTripGroup.cancelled: RiderTripsBucket(),
    },
  });

  RiderTripsBucket get currentBucket =>
      buckets[activeGroup] ?? const RiderTripsBucket();

  List<RiderTrip> get visibleItems => currentBucket.items;
  bool get hasLoaded => currentBucket.hasLoaded;
  bool get isLoading => currentBucket.isLoading;
  bool get isLoadingMore => currentBucket.isLoadingMore;
  bool get hasMore => currentBucket.hasMore;
  Object? get error => currentBucket.error;

  bool get hasActiveTrip => (buckets[RiderTripGroup.active]?.items ?? const [])
      .any((t) => t.isAssigned);

  RiderTripsListState copyWith({
    RiderTripGroup? activeGroup,
    Map<RiderTripGroup, RiderTripsBucket>? buckets,
  }) {
    return RiderTripsListState(
      activeGroup: activeGroup ?? this.activeGroup,
      buckets: buckets ?? this.buckets,
    );
  }
}

class RiderTripsListController extends StateNotifier<RiderTripsListState> {
  static const int pageSize = 20;

  final RiderRepository _repository;

  RiderTripsListController(this._repository)
      : super(const RiderTripsListState()) {
    unawaited(loadGroup(RiderTripGroup.active));
  }

  Future<void> selectGroup(
    RiderTripGroup group, {
    bool forceRefresh = false,
  }) async {
    state = state.copyWith(activeGroup: group);
    final bucket = state.buckets[group] ?? const RiderTripsBucket();
    if (forceRefresh || !bucket.hasLoaded) {
      await loadGroup(group, silent: bucket.hasLoaded);
    }
  }

  Future<void> refresh({bool silent = false}) async {
    await loadGroup(state.activeGroup, silent: silent);
  }

  Future<void> loadGroup(RiderTripGroup group, {bool silent = false}) async {
    final current = state.buckets[group] ?? const RiderTripsBucket();
    if (!silent) {
      _updateBucket(
        group,
        current.copyWith(isLoading: true, clearError: true),
      );
    }
    try {
      final page = await _repository.listTrips(
        group: group,
        page: 1,
        pageSize: pageSize,
      );
      if (!mounted) return;
      _updateBucket(
        group,
        RiderTripsBucket(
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
    final bucket = state.buckets[group] ?? const RiderTripsBucket();
    if (!bucket.hasLoaded ||
        bucket.isLoading ||
        bucket.isLoadingMore ||
        !bucket.hasMore) {
      return;
    }

    _updateBucket(group, bucket.copyWith(isLoadingMore: true));
    try {
      final nextPage = await _repository.listTrips(
        group: group,
        page: bucket.page + 1,
        pageSize: pageSize,
      );
      if (!mounted) return;
      final seen = bucket.items.map((t) => t.tripId).toSet();
      final merged = List<RiderTrip>.from(bucket.items);
      for (final item in nextPage.items) {
        if (seen.add(item.tripId)) {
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

  /// Resolves an active trip id for a rider notification that carried only
  /// `orderId`. Refreshes Active trips if not yet loaded.
  Future<String?> findActiveTripIdForOrder(String orderId) async {
    final trimmed = orderId.trim();
    if (trimmed.isEmpty) return null;
    final activeBucket = state.buckets[RiderTripGroup.active];
    if (activeBucket == null || !activeBucket.hasLoaded) {
      await loadGroup(RiderTripGroup.active, silent: true);
    }
    final items = state.buckets[RiderTripGroup.active]?.items ?? const [];
    for (final trip in items) {
      if (trip.orderId == trimmed) return trip.tripId;
    }
    return null;
  }

  void _updateBucket(RiderTripGroup group, RiderTripsBucket bucket) {
    final next = Map<RiderTripGroup, RiderTripsBucket>.from(state.buckets);
    next[group] = bucket;
    state = state.copyWith(buckets: next);
  }
}

final riderTripsListControllerProvider =
    StateNotifierProvider<RiderTripsListController, RiderTripsListState>(
  (ref) => RiderTripsListController(ref.watch(riderRepositoryProvider)),
);

/// Goods to hand to another rider. Loads again whenever the active trips do,
/// because that is when a trip can have moved to someone else.
final riderGoodsToPassOnProvider =
    FutureProvider.autoDispose<List<GoodsToPassOn>>((ref) async {
  final hasLoaded = ref.watch(
    riderTripsListControllerProvider.select(
      (s) => s.buckets[RiderTripGroup.active]?.hasLoaded ?? false,
    ),
  );
  ref.watch(
    riderTripsListControllerProvider.select(
      (s) => s.buckets[RiderTripGroup.active]?.items,
    ),
  );
  if (!hasLoaded) return const [];
  return ref.watch(riderRepositoryProvider).listGoodsToPassOn();
});

class RiderTripDetailState {
  final RiderTrip? trip;
  final bool isLoading;
  final bool isSubmitting;
  final Object? error;

  const RiderTripDetailState({
    this.trip,
    this.isLoading = true,
    this.isSubmitting = false,
    this.error,
  });

  RiderTripDetailState copyWith({
    RiderTrip? trip,
    bool? isLoading,
    bool? isSubmitting,
    Object? error,
    bool clearError = false,
  }) {
    return RiderTripDetailState(
      trip: trip ?? this.trip,
      isLoading: isLoading ?? this.isLoading,
      isSubmitting: isSubmitting ?? this.isSubmitting,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class RiderTripDetailController extends StateNotifier<RiderTripDetailState> {
  final String tripId;
  final RiderRepository _repository;

  RiderTripDetailController({
    required this.tripId,
    required RiderRepository repository,
  })  : _repository = repository,
        super(const RiderTripDetailState()) {
    unawaited(load());
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final trip = await _repository.getTrip(tripId);
      if (!mounted) return;
      state = state.copyWith(
        trip: trip,
        isLoading: false,
        clearError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  void applyUpdatedTrip(RiderTrip updated) {
    if (!mounted) return;
    state = state.copyWith(
      trip: updated,
      isLoading: false,
      clearError: true,
    );
  }

  Future<String> uploadHandoverPhoto({
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  }) {
    return _repository.uploadHandoverPhoto(
      tripId: tripId,
      stage: stage,
      bytes: bytes,
      contentType: contentType,
    );
  }

  Future<RiderTrip> confirmHandover({
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) async {
    state = state.copyWith(isSubmitting: true);
    try {
      final updated = await _repository.confirmHandover(
        tripId: tripId,
        stage: stage,
        input: input,
      );
      if (!mounted) return updated;
      state = state.copyWith(
        trip: updated,
        isSubmitting: false,
        clearError: true,
      );
      return updated;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
        await load(silent: true);
      }
      rethrow;
    } on HandoverLockedFailure {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<void> reportIssue({
    required String subject,
    required String description,
  }) async {
    final orderId = state.trip?.orderId;
    if (orderId == null || orderId.isEmpty) return;
    state = state.copyWith(isSubmitting: true);
    try {
      await _repository.createSupportTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );
      if (!mounted) return;
      state = state.copyWith(isSubmitting: false);
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<void> raiseOrderDispute({required String reason}) async {
    final orderId = state.trip?.orderId;
    if (orderId == null || orderId.isEmpty) return;
    state = state.copyWith(isSubmitting: true);
    try {
      await _repository.raiseOrderDispute(orderId: orderId, reason: reason);
      if (!mounted) return;
      state = state.copyWith(isSubmitting: false);
      await load(silent: true);
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<RiderTrip> reportCustomerUnavailable({
    required double latitude,
    required double longitude,
    String? note,
  }) async {
    state = state.copyWith(isSubmitting: true);
    try {
      final updated = await _repository.reportCustomerUnavailable(
        tripId: tripId,
        latitude: latitude,
        longitude: longitude,
        note: note,
      );
      if (!mounted) return updated;
      state = state.copyWith(
        trip: updated,
        isSubmitting: false,
        clearError: true,
      );
      return updated;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<OrderClaimResult> fileClaim(OrderClaimRequest request) async {
    final orderId = state.trip?.orderId;
    if (orderId == null || orderId.isEmpty) {
      throw const ValidationFailure('Order details are not loaded yet.');
    }
    state = state.copyWith(isSubmitting: true);
    try {
      final result = await _repository.fileClaim(
        orderId: orderId,
        request: request,
      );
      if (!mounted) return result;
      state = state.copyWith(isSubmitting: false);
      await load(silent: true);
      return result;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }
}

final riderTripDetailControllerProvider = StateNotifierProvider.autoDispose
    .family<RiderTripDetailController, RiderTripDetailState, String>(
  (ref, tripId) => RiderTripDetailController(
    tripId: tripId,
    repository: ref.watch(riderRepositoryProvider),
  ),
);
