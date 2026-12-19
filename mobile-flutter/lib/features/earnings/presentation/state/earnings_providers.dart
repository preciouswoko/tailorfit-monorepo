import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';

import '../../../../core/network/api_client.dart';
import '../../data/datasources/earnings_remote_datasource.dart';
import '../../data/repositories/earnings_repository_impl.dart';
import '../../domain/entities/earnings_entities.dart';
import '../../domain/repositories/earnings_repository.dart';

final earningsRepositoryProvider = Provider<EarningsRepository>((ref) {
  return EarningsRepositoryImpl(
    EarningsRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

/// Reads `"latitude,longitude"` ONLY when location permission is already
/// granted. Never prompts the user for permission.
typedef PassiveLocationReader = Future<String?> Function();

final passiveLocationReaderProvider = Provider<PassiveLocationReader>((ref) {
  return () async {
    try {
      final enabled = await Geolocator.isLocationServiceEnabled();
      if (!enabled) return null;
      final permission = await Geolocator.checkPermission();
      if (permission != LocationPermission.whileInUse &&
          permission != LocationPermission.always) {
        return null;
      }
      final pos = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.low,
          timeLimit: Duration(seconds: 5),
        ),
      ).catchError((_) async {
        final last = await Geolocator.getLastKnownPosition();
        if (last == null) throw StateError('No last known position');
        return last;
      });
      return '${pos.latitude},${pos.longitude}';
    } catch (_) {
      return null;
    }
  };
});

final payoutAccountProvider = FutureProvider<PayoutAccount?>((ref) async {
  return ref.watch(earningsRepositoryProvider).getPayoutAccount();
});

final payoutBanksProvider = FutureProvider<List<PayoutBank>>((ref) async {
  return ref.watch(earningsRepositoryProvider).listBanks();
});

final tailorDebtProvider = FutureProvider<TailorDebt>((ref) async {
  return ref.watch(earningsRepositoryProvider).getTailorDebt();
});

class EarningsFeedState {
  final List<PayoutItem> payouts;
  final int payoutsPage;
  final int payoutsTotal;
  final bool payoutsLoading;
  final bool payoutsLoadingMore;
  final Object? payoutsError;

  final List<FabricInvoice> invoices;
  final FabricInvoiceStatus? invoiceFilter;
  final bool invoicesLoading;
  final Object? invoicesError;

  const EarningsFeedState({
    this.payouts = const [],
    this.payoutsPage = 0,
    this.payoutsTotal = 0,
    this.payoutsLoading = true,
    this.payoutsLoadingMore = false,
    this.payoutsError,
    this.invoices = const [],
    this.invoiceFilter,
    this.invoicesLoading = true,
    this.invoicesError,
  });

  bool get hasMorePayouts => payouts.length < payoutsTotal;

  EarningsFeedState copyWith({
    List<PayoutItem>? payouts,
    int? payoutsPage,
    int? payoutsTotal,
    bool? payoutsLoading,
    bool? payoutsLoadingMore,
    Object? payoutsError,
    bool clearPayoutsError = false,
    List<FabricInvoice>? invoices,
    FabricInvoiceStatus? invoiceFilter,
    bool clearInvoiceFilter = false,
    bool? invoicesLoading,
    Object? invoicesError,
    bool clearInvoicesError = false,
  }) {
    return EarningsFeedState(
      payouts: payouts ?? this.payouts,
      payoutsPage: payoutsPage ?? this.payoutsPage,
      payoutsTotal: payoutsTotal ?? this.payoutsTotal,
      payoutsLoading: payoutsLoading ?? this.payoutsLoading,
      payoutsLoadingMore: payoutsLoadingMore ?? this.payoutsLoadingMore,
      payoutsError:
          clearPayoutsError ? null : (payoutsError ?? this.payoutsError),
      invoices: invoices ?? this.invoices,
      invoiceFilter:
          clearInvoiceFilter ? null : (invoiceFilter ?? this.invoiceFilter),
      invoicesLoading: invoicesLoading ?? this.invoicesLoading,
      invoicesError:
          clearInvoicesError ? null : (invoicesError ?? this.invoicesError),
    );
  }
}

class EarningsFeedController extends StateNotifier<EarningsFeedState> {
  static const int pageSize = 20;

  final EarningsRepository _repository;

  EarningsFeedController(this._repository) : super(const EarningsFeedState()) {
    unawaited(refreshAll());
  }

  Future<void> refreshAll({bool silent = false}) async {
    await Future.wait([
      loadPayouts(silent: silent),
      loadInvoices(silent: silent),
    ]);
  }

  Future<void> loadPayouts({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(payoutsLoading: true, clearPayoutsError: true);
    }
    try {
      final page = await _repository.listMyPayouts(page: 1, pageSize: pageSize);
      if (!mounted) return;
      state = state.copyWith(
        payouts: page.items,
        payoutsPage: page.page,
        payoutsTotal: page.total,
        payoutsLoading: false,
        clearPayoutsError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(payoutsLoading: false, payoutsError: error);
    }
  }

  Future<void> loadMorePayouts() async {
    if (state.payoutsLoading ||
        state.payoutsLoadingMore ||
        !state.hasMorePayouts) {
      return;
    }
    state = state.copyWith(payoutsLoadingMore: true);
    try {
      final next = await _repository.listMyPayouts(
        page: state.payoutsPage + 1,
        pageSize: pageSize,
      );
      if (!mounted) return;
      final existing = state.payouts.map((p) => p.payoutId).toSet();
      final merged = [
        ...state.payouts,
        for (final item in next.items)
          if (!existing.contains(item.payoutId)) item,
      ];
      state = state.copyWith(
        payouts: merged,
        payoutsPage: next.page,
        payoutsTotal: next.total,
        payoutsLoadingMore: false,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(
        payoutsLoadingMore: false,
        payoutsError: error,
      );
    }
  }

  Future<void> setInvoiceFilter(FabricInvoiceStatus? filter) async {
    state = state.copyWith(
      invoiceFilter: filter,
      clearInvoiceFilter: filter == null,
    );
    await loadInvoices();
  }

  Future<void> loadInvoices({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(invoicesLoading: true, clearInvoicesError: true);
    }
    try {
      final page = await _repository.listFabricInvoices(
        status: state.invoiceFilter,
        page: 1,
        pageSize: 50,
      );
      if (!mounted) return;
      state = state.copyWith(
        invoices: page.items,
        invoicesLoading: false,
        clearInvoicesError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(invoicesLoading: false, invoicesError: error);
    }
  }
}

final earningsFeedControllerProvider =
    StateNotifierProvider<EarningsFeedController, EarningsFeedState>(
  (ref) => EarningsFeedController(ref.watch(earningsRepositoryProvider)),
);
