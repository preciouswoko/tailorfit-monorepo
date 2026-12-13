import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/network/api_client.dart';
import '../../../checkout/domain/services/last_addresses_store.dart';
import '../../../checkout/presentation/state/checkout_providers.dart';
import '../../../tailor_studio/domain/services/tailor_media_and_location_service.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../data/datasources/tailor_matching_remote_datasource.dart';
import '../../data/repositories/tailor_matching_repository_impl.dart';
import '../../domain/entities/tailor_matching_entities.dart';
import '../../domain/repositories/tailor_matching_repository.dart';

final tailorMatchingRepositoryProvider = Provider<TailorMatchingRepository>(
  (ref) => TailorMatchingRepositoryImpl(
    TailorMatchingRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

/// Checks the customer's saved delivery address pin first; if absent, falls
/// back to device GPS via [ShopLocationService].
class DefaultCustomerMatchLocationResolver
    implements CustomerMatchLocationResolver {
  final LastAddressesStore _addressesStore;
  final ShopLocationService _locationService;

  const DefaultCustomerMatchLocationResolver({
    required LastAddressesStore addressesStore,
    required ShopLocationService locationService,
  })  : _addressesStore = addressesStore,
        _locationService = locationService;

  @override
  Future<CustomerMatchLocation?> resolveLocation() async {
    final saved = await _addressesStore.load();
    final delivery = saved.deliveryAddress;
    if (delivery != null &&
        delivery.latitude != null &&
        delivery.longitude != null) {
      final city = delivery.city.trim();
      return CustomerMatchLocation(
        latitude: delivery.latitude!,
        longitude: delivery.longitude!,
        label: city.isNotEmpty ? 'Saved address ($city)' : 'Saved address',
        fromSavedAddress: true,
      );
    }

    try {
      final coords = await _locationService.getCurrentLocation();
      return CustomerMatchLocation(
        latitude: coords.latitude,
        longitude: coords.longitude,
        label: 'Current location',
        fromSavedAddress: false,
      );
    } catch (_) {
      return null;
    }
  }
}

final customerMatchLocationResolverProvider =
    Provider<CustomerMatchLocationResolver>((ref) {
  return DefaultCustomerMatchLocationResolver(
    addressesStore: ref.watch(lastAddressesStoreProvider),
    locationService: ref.watch(shopLocationServiceProvider),
  );
});

enum MatchLocationStatus { resolving, ready, unavailable }

class TailorMatchingState {
  final MatchLocationStatus locationStatus;
  final CustomerMatchLocation? location;
  final TailorMatchFilter filter;
  final List<TailorMatch> items;
  final int page;
  final int total;
  final double searchedRadiusKm;
  final bool widened;
  final bool isLoadingInitial;
  final bool isLoadingMore;
  final Object? error;
  final Object? loadMoreError;

  const TailorMatchingState({
    this.locationStatus = MatchLocationStatus.resolving,
    this.location,
    this.filter = const TailorMatchFilter(),
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.searchedRadiusKm = 0,
    this.widened = false,
    this.isLoadingInitial = false,
    this.isLoadingMore = false,
    this.error,
    this.loadMoreError,
  });

  bool get hasMore => items.length < total;

  TailorMatchingState copyWith({
    MatchLocationStatus? locationStatus,
    CustomerMatchLocation? location,
    bool clearLocation = false,
    TailorMatchFilter? filter,
    List<TailorMatch>? items,
    int? page,
    int? total,
    double? searchedRadiusKm,
    bool? widened,
    bool? isLoadingInitial,
    bool? isLoadingMore,
    Object? error,
    bool clearError = false,
    Object? loadMoreError,
    bool clearLoadMoreError = false,
  }) {
    return TailorMatchingState(
      locationStatus: locationStatus ?? this.locationStatus,
      location: clearLocation ? null : (location ?? this.location),
      filter: filter ?? this.filter,
      items: items ?? this.items,
      page: page ?? this.page,
      total: total ?? this.total,
      searchedRadiusKm: searchedRadiusKm ?? this.searchedRadiusKm,
      widened: widened ?? this.widened,
      isLoadingInitial: isLoadingInitial ?? this.isLoadingInitial,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      error: clearError ? null : (error ?? this.error),
      loadMoreError:
          clearLoadMoreError ? null : (loadMoreError ?? this.loadMoreError),
    );
  }
}

class TailorMatchingController extends StateNotifier<TailorMatchingState> {
  static const int _pageSize = 20;

  final TailorMatchingRepository _repository;
  final CustomerMatchLocationResolver _locationResolver;
  int _generation = 0;

  TailorMatchingController({
    required TailorMatchingRepository repository,
    required CustomerMatchLocationResolver locationResolver,
  })  : _repository = repository,
        _locationResolver = locationResolver,
        super(const TailorMatchingState()) {
    initialize();
  }

  Future<void> initialize() async {
    final token = ++_generation;
    state = state.copyWith(
      locationStatus: MatchLocationStatus.resolving,
      isLoadingInitial: true,
      clearError: true,
      clearLoadMoreError: true,
    );

    final location = await _locationResolver.resolveLocation();
    if (!mounted || token != _generation) return;

    if (location == null) {
      state = state.copyWith(
        locationStatus: MatchLocationStatus.unavailable,
        clearLocation: true,
        isLoadingInitial: false,
        items: const [],
        total: 0,
        page: 0,
        widened: false,
      );
      return;
    }

    state = state.copyWith(
      locationStatus: MatchLocationStatus.ready,
      location: location,
    );
    await _loadPage(page: 1, replace: true, expectedGeneration: token);
  }

  Future<void> setManualLocation(CustomerMatchLocation location) async {
    final token = ++_generation;
    state = state.copyWith(
      locationStatus: MatchLocationStatus.ready,
      location: location,
      clearError: true,
      clearLoadMoreError: true,
    );
    await _loadPage(page: 1, replace: true, expectedGeneration: token);
  }

  Future<void> applyFilter(TailorMatchFilter filter) async {
    state = state.copyWith(filter: filter);
    if (state.location == null) return;
    final token = ++_generation;
    await _loadPage(page: 1, replace: true, expectedGeneration: token);
  }

  Future<void> clearFilters() => applyFilter(const TailorMatchFilter());

  Future<void> refresh() async {
    if (state.location == null) {
      await initialize();
      return;
    }
    final token = ++_generation;
    await _loadPage(page: 1, replace: true, expectedGeneration: token);
  }

  Future<void> loadNextPage() async {
    if (state.location == null ||
        state.isLoadingInitial ||
        state.isLoadingMore ||
        !state.hasMore) {
      return;
    }
    await _loadPage(
      page: state.page + 1,
      replace: false,
      expectedGeneration: _generation,
    );
  }

  Future<void> _loadPage({
    required int page,
    required bool replace,
    required int expectedGeneration,
  }) async {
    final loc = state.location;
    if (loc == null) return;

    if (replace) {
      state = state.copyWith(
        isLoadingInitial: true,
        clearError: true,
        clearLoadMoreError: true,
      );
    } else {
      state = state.copyWith(
        isLoadingMore: true,
        clearLoadMoreError: true,
      );
    }

    try {
      final result = await _repository.findMatches(
        latitude: loc.latitude,
        longitude: loc.longitude,
        filter: state.filter,
        page: page,
        pageSize: _pageSize,
      );
      if (!mounted || expectedGeneration != _generation) return;

      final combined =
          replace ? result.items : <TailorMatch>[...state.items, ...result.items];
      state = state.copyWith(
        items: combined,
        page: result.page,
        total: result.total,
        searchedRadiusKm: result.searchedRadiusKm,
        widened: result.widened,
        isLoadingInitial: false,
        isLoadingMore: false,
        clearError: true,
        clearLoadMoreError: true,
      );
    } catch (err) {
      if (!mounted || expectedGeneration != _generation) return;
      if (replace) {
        state = state.copyWith(
          isLoadingInitial: false,
          error: err,
        );
      } else {
        state = state.copyWith(
          isLoadingMore: false,
          loadMoreError: err,
        );
      }
    }
  }
}

final tailorMatchingControllerProvider = StateNotifierProvider.autoDispose<
    TailorMatchingController, TailorMatchingState>((ref) {
  return TailorMatchingController(
    repository: ref.watch(tailorMatchingRepositoryProvider),
    locationResolver: ref.watch(customerMatchLocationResolverProvider),
  );
});
