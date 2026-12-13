import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/network/api_client.dart';
import '../../data/datasources/custom_request_remote_datasource.dart';
import '../../data/repositories/custom_request_repository_impl.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../../domain/repositories/custom_request_repository.dart';

final customRequestRepositoryProvider =
    Provider<CustomRequestRepository>((ref) {
  return CustomRequestRepositoryImpl(
    CustomRequestRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

class CustomerCustomRequestsState {
  final List<CustomRequestSummary> items;
  final bool isLoading;
  final bool isLoadingMore;
  final bool hasLoaded;
  final int page;
  final int total;
  final Object? error;

  const CustomerCustomRequestsState({
    this.items = const [],
    this.isLoading = false,
    this.isLoadingMore = false,
    this.hasLoaded = false,
    this.page = 0,
    this.total = 0,
    this.error,
  });

  bool get hasMore => items.length < total;

  CustomerCustomRequestsState copyWith({
    List<CustomRequestSummary>? items,
    bool? isLoading,
    bool? isLoadingMore,
    bool? hasLoaded,
    int? page,
    int? total,
    Object? error,
    bool clearError = false,
  }) =>
      CustomerCustomRequestsState(
        items: items ?? this.items,
        isLoading: isLoading ?? this.isLoading,
        isLoadingMore: isLoadingMore ?? this.isLoadingMore,
        hasLoaded: hasLoaded ?? this.hasLoaded,
        page: page ?? this.page,
        total: total ?? this.total,
        error: clearError ? null : (error ?? this.error),
      );
}

class CustomerCustomRequestsController
    extends StateNotifier<CustomerCustomRequestsState> {
  final CustomRequestRepository _repo;

  CustomerCustomRequestsController(this._repo)
      : super(const CustomerCustomRequestsState()) {
    refresh();
  }

  Future<void> refresh({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final result = await _repo.listMyRequests(page: 1, pageSize: 20);
      if (!mounted) return;
      state = state.copyWith(
        items: result.items,
        isLoading: false,
        hasLoaded: true,
        page: result.page,
        total: result.total,
        clearError: true,
      );
    } catch (e) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    if (state.isLoading || state.isLoadingMore || !state.hasMore) return;
    state = state.copyWith(isLoadingMore: true);
    try {
      final nextPage = state.page + 1;
      final result = await _repo.listMyRequests(page: nextPage, pageSize: 20);
      if (!mounted) return;
      state = state.copyWith(
        items: [...state.items, ...result.items],
        isLoadingMore: false,
        page: result.page,
        total: result.total,
      );
    } catch (_) {
      if (!mounted) return;
      state = state.copyWith(isLoadingMore: false);
    }
  }
}

final customerCustomRequestsProvider = StateNotifierProvider.autoDispose<
    CustomerCustomRequestsController, CustomerCustomRequestsState>((ref) {
  return CustomerCustomRequestsController(
    ref.watch(customRequestRepositoryProvider),
  );
});

final customRequestDetailProvider = FutureProvider.autoDispose
    .family<CustomRequestDetail, String>((ref, requestId) {
  return ref.watch(customRequestRepositoryProvider).getRequestDetail(requestId);
});

enum TailorBoardFilter {
  all('All requests'),
  hasMaterial('Has fabric'),
  needsMaterial('Needs material'),
  quoted('My quotes');

  final String label;
  const TailorBoardFilter(this.label);
}

class TailorCustomBoardState {
  final List<TailorCustomRequestItem> items;
  final TailorBoardFilter filter;
  final bool isLoading;
  final bool isLoadingMore;
  final bool hasLoaded;
  final int page;
  final int total;
  final Object? error;

  const TailorCustomBoardState({
    this.items = const [],
    this.filter = TailorBoardFilter.all,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.hasLoaded = false,
    this.page = 0,
    this.total = 0,
    this.error,
  });

  bool get hasMore => items.length < total;

  TailorCustomBoardState copyWith({
    List<TailorCustomRequestItem>? items,
    TailorBoardFilter? filter,
    bool? isLoading,
    bool? isLoadingMore,
    bool? hasLoaded,
    int? page,
    int? total,
    Object? error,
    bool clearError = false,
  }) =>
      TailorCustomBoardState(
        items: items ?? this.items,
        filter: filter ?? this.filter,
        isLoading: isLoading ?? this.isLoading,
        isLoadingMore: isLoadingMore ?? this.isLoadingMore,
        hasLoaded: hasLoaded ?? this.hasLoaded,
        page: page ?? this.page,
        total: total ?? this.total,
        error: clearError ? null : (error ?? this.error),
      );
}

class TailorCustomBoardController
    extends StateNotifier<TailorCustomBoardState> {
  final CustomRequestRepository _repo;

  TailorCustomBoardController(this._repo)
      : super(const TailorCustomBoardState()) {
    refresh();
  }

  Future<void> setFilter(TailorBoardFilter filter) async {
    if (state.filter == filter && state.hasLoaded) return;
    state = state.copyWith(filter: filter);
    await refresh();
  }

  Future<void> refresh({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final result = await _fetchPage(1);
      if (!mounted) return;
      state = state.copyWith(
        items: result.items,
        isLoading: false,
        hasLoaded: true,
        page: result.page,
        total: result.total,
        clearError: true,
      );
    } catch (e) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    if (state.isLoading || state.isLoadingMore || !state.hasMore) return;
    state = state.copyWith(isLoadingMore: true);
    try {
      final result = await _fetchPage(state.page + 1);
      if (!mounted) return;
      state = state.copyWith(
        items: [...state.items, ...result.items],
        isLoadingMore: false,
        page: result.page,
        total: result.total,
      );
    } catch (_) {
      if (!mounted) return;
      state = state.copyWith(isLoadingMore: false);
    }
  }

  Future<TailorCustomRequestBoardPage> _fetchPage(int page) {
    final bool? hasMaterial = switch (state.filter) {
      TailorBoardFilter.hasMaterial => true,
      TailorBoardFilter.needsMaterial => false,
      _ => null,
    };
    final quotedOnly = state.filter == TailorBoardFilter.quoted;
    return _repo.listTailorBoard(
      hasMaterial: hasMaterial,
      quotedOnly: quotedOnly,
      page: page,
      pageSize: 20,
    );
  }
}

final tailorCustomBoardProvider = StateNotifierProvider.autoDispose<
    TailorCustomBoardController, TailorCustomBoardState>((ref) {
  return TailorCustomBoardController(
    ref.watch(customRequestRepositoryProvider),
  );
});
