import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/network/api_client.dart';
import '../../data/datasources/vouchers_remote_datasource.dart';
import '../../data/repositories/vouchers_repository_impl.dart';
import '../../domain/entities/voucher_entities.dart';
import '../../domain/repositories/vouchers_repository.dart';

final vouchersRepositoryProvider = Provider<VouchersRepository>(
  (ref) => VouchersRepositoryImpl(
    VouchersRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

/// The customer's vouchers. The argument is the tailor they are checking out
/// with, or null for the Vouchers page.
final myVouchersProvider =
    FutureProvider.autoDispose.family<List<CustomerVoucher>, String?>(
  (ref, tailorId) =>
      ref.watch(vouchersRepositoryProvider).getMyVouchers(tailorId: tailorId),
);

class TailorVouchersState {
  final List<TailorVoucher> items;
  final int page;
  final int total;
  final bool isLoading;
  final bool isLoadingMore;
  final Object? error;

  const TailorVouchersState({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.isLoading = false,
    this.isLoadingMore = false,
    this.error,
  });

  bool get hasMore => items.length < total;
}

class TailorVouchersController extends StateNotifier<TailorVouchersState> {
  final VouchersRepository _repository;
  int _generation = 0;

  TailorVouchersController(this._repository)
      : super(const TailorVouchersState(isLoading: true)) {
    refresh();
  }

  /// Reloads the first page, keeping the current codes on screen meanwhile.
  Future<void> refresh() async {
    final generation = ++_generation;
    state = TailorVouchersState(
      items: state.items,
      page: state.page,
      total: state.total,
      isLoading: true,
    );
    try {
      final result = await _repository.getTailorVouchers();
      if (!mounted || generation != _generation) return;
      state = TailorVouchersState(
        items: result.items,
        page: result.page,
        total: result.total,
      );
    } catch (error) {
      if (!mounted || generation != _generation) return;
      state = TailorVouchersState(error: error);
    }
  }

  Future<void> loadMore() async {
    if (state.isLoading || state.isLoadingMore || !state.hasMore) return;
    final generation = _generation;
    final before = state;
    state = TailorVouchersState(
      items: before.items,
      page: before.page,
      total: before.total,
      isLoadingMore: true,
    );
    try {
      final result = await _repository.getTailorVouchers(page: before.page + 1);
      if (!mounted || generation != _generation) return;
      state = TailorVouchersState(
        items: [...before.items, ...result.items],
        page: result.page,
        total: result.total,
      );
    } catch (_) {
      if (!mounted || generation != _generation) return;
      // The codes already loaded stay; "Show more" is offered again.
      state = before;
    }
  }

  /// Stops a code for good. Throws the failure for the page to show.
  Future<void> stop(String voucherId) async {
    final stopped = await _repository.stopTailorVoucher(voucherId);
    if (!mounted) return;
    state = TailorVouchersState(
      items: [
        for (final voucher in state.items)
          voucher.terms.voucherId == voucherId ? stopped : voucher,
      ],
      page: state.page,
      total: state.total,
    );
  }
}

final tailorVouchersControllerProvider = StateNotifierProvider.autoDispose<
    TailorVouchersController, TailorVouchersState>(
  (ref) => TailorVouchersController(ref.watch(vouchersRepositoryProvider)),
);
