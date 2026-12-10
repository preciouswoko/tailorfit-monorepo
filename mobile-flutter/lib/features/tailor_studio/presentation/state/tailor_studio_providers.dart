import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/tailor_studio_remote_datasource.dart';
import '../../data/repositories/tailor_studio_repository_impl.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../../domain/repositories/tailor_studio_repository.dart';
import '../../domain/services/tailor_media_and_location_service.dart';

final tailorStudioRepositoryProvider = Provider<TailorStudioRepository>(
  (ref) => TailorStudioRepositoryImpl(
    TailorStudioRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

final shopLocationServiceProvider = Provider<ShopLocationService>(
  (_) => GeolocatorShopLocationService(),
);

final studioFilePickerServiceProvider = Provider<StudioFilePickerService>(
  (_) => DeviceStudioFilePickerService(),
);

/// Current tailor profile, or `null` when the tailor has not completed onboarding (404).
final tailorProfileProvider = FutureProvider.autoDispose<TailorProfile?>(
  (ref) => ref.watch(tailorStudioRepositoryProvider).getMyProfile(),
);

/// Single design detail owned by the signed-in tailor.
final tailorDesignDetailProvider =
    FutureProvider.autoDispose.family<TailorDesign, String>(
  (ref, designId) =>
      ref.watch(tailorStudioRepositoryProvider).getMyDesign(designId),
);

/// Filter applied in the Tailor Catalogue tab (`null` = All active designs).
final tailorDesignFilterProvider = StateProvider<DesignStatus?>((ref) => null);

class TailorCatalogueState {
  final List<TailorDesign> items;
  final int page;
  final int total;
  final bool isLoading;
  final bool isLoadingMore;
  final bool hasProfile;
  final Object? error;

  const TailorCatalogueState({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.hasProfile = true,
    this.error,
  });

  bool get hasMore => items.length < total;

  TailorCatalogueState copyWith({
    List<TailorDesign>? items,
    int? page,
    int? total,
    bool? isLoading,
    bool? isLoadingMore,
    bool? hasProfile,
    Object? error,
    bool clearError = false,
  }) {
    return TailorCatalogueState(
      items: items ?? this.items,
      page: page ?? this.page,
      total: total ?? this.total,
      isLoading: isLoading ?? this.isLoading,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      hasProfile: hasProfile ?? this.hasProfile,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class TailorCatalogueController extends StateNotifier<TailorCatalogueState> {
  final TailorStudioRepository _repo;
  final DesignStatus? _statusFilter;
  int _requestId = 0;

  TailorCatalogueController(this._repo, this._statusFilter)
      : super(const TailorCatalogueState(isLoading: true)) {
    refresh();
  }

  Future<void> refresh() async {
    final id = ++_requestId;
    state = state.copyWith(isLoading: true, clearError: true);
    try {
      final result = await _repo.getMyDesigns(
        status: _statusFilter,
        page: 1,
      );
      if (!mounted || id != _requestId) return;
      state = TailorCatalogueState(
        items: result.items,
        page: result.page,
        total: result.total,
        hasProfile: true,
      );
    } on NotFoundFailure {
      if (!mounted || id != _requestId) return;
      state = const TailorCatalogueState(
        items: [],
        page: 1,
        total: 0,
        hasProfile: false,
      );
    } catch (e) {
      if (!mounted || id != _requestId) return;
      state = state.copyWith(isLoading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    if (state.isLoading || state.isLoadingMore || !state.hasMore) return;
    final id = _requestId;
    state = state.copyWith(isLoadingMore: true);
    try {
      final nextPage = state.page + 1;
      final result = await _repo.getMyDesigns(
        status: _statusFilter,
        page: nextPage,
      );
      if (!mounted || id != _requestId) return;
      state = state.copyWith(
        items: [...state.items, ...result.items],
        page: result.page,
        total: result.total,
        isLoadingMore: false,
      );
    } catch (_) {
      if (!mounted || id != _requestId) return;
      state = state.copyWith(isLoadingMore: false);
    }
  }
}

final tailorCatalogueControllerProvider = StateNotifierProvider.autoDispose<
    TailorCatalogueController, TailorCatalogueState>(
  (ref) => TailorCatalogueController(
    ref.watch(tailorStudioRepositoryProvider),
    ref.watch(tailorDesignFilterProvider),
  ),
);
