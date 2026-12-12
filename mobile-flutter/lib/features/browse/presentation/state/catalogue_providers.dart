import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/catalogue_remote_datasource.dart';
import '../../data/repositories/catalogue_repository_impl.dart';
import '../../domain/entities/catalogue_entities.dart';
import '../../domain/repositories/catalogue_repository.dart';

final catalogueRepositoryProvider = Provider<CatalogueRepository>((ref) {
  return CatalogueRepositoryImpl(
    CatalogueRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final bestSellersProvider = FutureProvider.autoDispose
    .family<PagedResult<DesignSummary>, DesignCategory?>((ref, category) {
  return ref
      .watch(catalogueRepositoryProvider)
      .getBestSellers(category: category, page: 1, pageSize: 10);
});

final featuredTailorsProvider =
    FutureProvider.autoDispose<PagedResult<TailorSummary>>((ref) {
  return ref
      .watch(catalogueRepositoryProvider)
      .getTailors(page: 1, pageSize: 10);
});

final designDetailProvider =
    FutureProvider.autoDispose.family<DesignDetail, String>((ref, designId) {
  return ref.watch(catalogueRepositoryProvider).getDesignDetail(designId);
});

final tailorProfileProvider = FutureProvider.autoDispose
    .family<TailorPublicProfile, String>((ref, tailorId) {
  return ref.watch(catalogueRepositoryProvider).getTailorProfile(tailorId);
});

class MarketSearchState {
  final DesignSearchFilter filter;
  final List<DesignSummary> items;
  final int page;
  final int total;
  final bool hasMore;
  final bool isLoadingInitial;
  final bool isLoadingMore;
  final Object? error;
  final Object? loadMoreError;

  const MarketSearchState({
    this.filter = const DesignSearchFilter(),
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasMore = false,
    this.isLoadingInitial = true,
    this.isLoadingMore = false,
    this.error,
    this.loadMoreError,
  });

  MarketSearchState copyWith({
    DesignSearchFilter? filter,
    List<DesignSummary>? items,
    int? page,
    int? total,
    bool? hasMore,
    bool? isLoadingInitial,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
    Object? loadMoreError,
    bool clearLoadMoreError = false,
  }) {
    return MarketSearchState(
      filter: filter ?? this.filter,
      items: items ?? this.items,
      page: page ?? this.page,
      total: total ?? this.total,
      hasMore: hasMore ?? this.hasMore,
      isLoadingInitial: isLoadingInitial ?? this.isLoadingInitial,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      error: clearError ? null : (error ?? this.error),
      loadMoreError:
          clearLoadMoreError ? null : (loadMoreError ?? this.loadMoreError),
    );
  }
}

class MarketSearchController extends AutoDisposeNotifier<MarketSearchState> {
  static const int pageSize = 20;
  int _requestToken = 0;
  bool _disposed = false;

  @override
  MarketSearchState build() {
    _disposed = false;
    ref.onDispose(() => _disposed = true);
    Future.microtask(() {
      if (!_disposed) _loadFirstPage();
    });
    return const MarketSearchState();
  }

  Future<void> applyFilter(DesignSearchFilter nextFilter) async {
    state = state.copyWith(
      filter: nextFilter,
      isLoadingInitial: true,
      isLoadingMore: false,
      items: const [],
      page: 0,
      total: 0,
      hasMore: false,
      clearError: true,
      clearLoadMoreError: true,
    );
    await _loadFirstPage();
  }

  Future<void> clearFilters() => applyFilter(const DesignSearchFilter());

  Future<void> refresh() => _loadFirstPage();

  Future<void> _loadFirstPage() async {
    final token = ++_requestToken;
    state = state.copyWith(
      isLoadingInitial: true,
      isLoadingMore: false,
      clearError: true,
      clearLoadMoreError: true,
    );
    try {
      final result = await ref.read(catalogueRepositoryProvider).searchDesigns(
            filter: state.filter,
            page: 1,
            pageSize: pageSize,
          );
      if (_disposed || token != _requestToken) return;
      state = state.copyWith(
        items: result.items,
        page: result.page,
        total: result.total,
        hasMore: result.hasMore,
        isLoadingInitial: false,
        clearError: true,
      );
    } catch (e) {
      if (_disposed || token != _requestToken) return;
      state = state.copyWith(
        isLoadingInitial: false,
        error: e,
      );
    }
  }

  Future<void> loadNextPage() async {
    if (_disposed ||
        state.isLoadingInitial ||
        state.isLoadingMore ||
        !state.hasMore) {
      return;
    }
    final token = _requestToken;
    final nextPage = state.page + 1;
    state = state.copyWith(isLoadingMore: true, clearLoadMoreError: true);
    try {
      final result = await ref.read(catalogueRepositoryProvider).searchDesigns(
            filter: state.filter,
            page: nextPage,
            pageSize: pageSize,
          );
      if (_disposed || token != _requestToken) return;
      state = state.copyWith(
        items: [...state.items, ...result.items],
        page: result.page,
        total: result.total,
        hasMore: result.hasMore,
        isLoadingMore: false,
        clearLoadMoreError: true,
      );
    } catch (e) {
      if (_disposed || token != _requestToken) return;
      state = state.copyWith(
        isLoadingMore: false,
        loadMoreError: e,
      );
    }
  }
}

final marketSearchControllerProvider =
    NotifierProvider.autoDispose<MarketSearchController, MarketSearchState>(
  MarketSearchController.new,
);

class TailorDesignsState {
  final List<DesignSummary> items;
  final int page;
  final int total;
  final bool hasMore;
  final bool isLoadingInitial;
  final bool isLoadingMore;
  final Object? error;
  final Object? loadMoreError;

  const TailorDesignsState({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasMore = false,
    this.isLoadingInitial = true,
    this.isLoadingMore = false,
    this.error,
    this.loadMoreError,
  });

  TailorDesignsState copyWith({
    List<DesignSummary>? items,
    int? page,
    int? total,
    bool? hasMore,
    bool? isLoadingInitial,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
    Object? loadMoreError,
    bool clearLoadMoreError = false,
  }) {
    return TailorDesignsState(
      items: items ?? this.items,
      page: page ?? this.page,
      total: total ?? this.total,
      hasMore: hasMore ?? this.hasMore,
      isLoadingInitial: isLoadingInitial ?? this.isLoadingInitial,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      error: clearError ? null : (error ?? this.error),
      loadMoreError:
          clearLoadMoreError ? null : (loadMoreError ?? this.loadMoreError),
    );
  }
}

class TailorDesignsController
    extends AutoDisposeFamilyNotifier<TailorDesignsState, String> {
  static const int pageSize = 20;
  bool _disposed = false;

  @override
  TailorDesignsState build(String arg) {
    _disposed = false;
    ref.onDispose(() => _disposed = true);
    Future.microtask(() {
      if (!_disposed) refresh();
    });
    return const TailorDesignsState();
  }

  Future<void> refresh() async {
    if (_disposed) return;
    state = state.copyWith(
      isLoadingInitial: true,
      isLoadingMore: false,
      clearError: true,
      clearLoadMoreError: true,
    );
    try {
      final result =
          await ref.read(catalogueRepositoryProvider).getTailorDesigns(
                arg,
                page: 1,
                pageSize: pageSize,
              );
      if (_disposed) return;
      state = state.copyWith(
        items: result.items,
        page: result.page,
        total: result.total,
        hasMore: result.hasMore,
        isLoadingInitial: false,
        clearError: true,
      );
    } catch (e) {
      if (_disposed) return;
      state = state.copyWith(isLoadingInitial: false, error: e);
    }
  }

  Future<void> loadNextPage() async {
    if (_disposed ||
        state.isLoadingInitial ||
        state.isLoadingMore ||
        !state.hasMore) {
      return;
    }
    final nextPage = state.page + 1;
    state = state.copyWith(isLoadingMore: true, clearLoadMoreError: true);
    try {
      final result =
          await ref.read(catalogueRepositoryProvider).getTailorDesigns(
                arg,
                page: nextPage,
                pageSize: pageSize,
              );
      if (_disposed) return;
      state = state.copyWith(
        items: [...state.items, ...result.items],
        page: result.page,
        total: result.total,
        hasMore: result.hasMore,
        isLoadingMore: false,
        clearLoadMoreError: true,
      );
    } catch (e) {
      if (_disposed) return;
      state = state.copyWith(isLoadingMore: false, loadMoreError: e);
    }
  }
}

final tailorDesignsControllerProvider = NotifierProvider.autoDispose
    .family<TailorDesignsController, TailorDesignsState, String>(
  TailorDesignsController.new,
);
