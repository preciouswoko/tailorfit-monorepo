import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/storage/preferences_storage.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../data/datasources/recent_searches_local_datasource.dart';
import '../../data/repositories/recent_searches_repository_impl.dart';
import '../../domain/entities/recent_searches.dart';
import '../../domain/repositories/recent_searches_repository.dart';

final recentSearchesRepositoryProvider =
    Provider<RecentSearchesRepository>((ref) {
  final userId = ref.watch(
    authControllerProvider.select((state) => state.session?.userId),
  );
  return RecentSearchesRepositoryImpl(
    RecentSearchesLocalDatasource(ref.watch(preferencesStorageProvider)),
    userId: userId,
  );
});

class RecentSearchesController extends StateNotifier<List<String>> {
  final RecentSearchesRepository _repository;
  late final Future<void> _loaded;

  RecentSearchesController(this._repository) : super(const []) {
    _loaded = _load();
  }

  Future<void> _load() async {
    final saved = await _repository.load();
    if (mounted) state = saved;
  }

  Future<void> record(String term) =>
      _update((current) => RecentSearches.add(current, term));

  Future<void> remove(String term) =>
      _update((current) => RecentSearches.remove(current, term));

  Future<void> clear() => _update((_) => const []);

  Future<void> _update(List<String> Function(List<String>) change) async {
    await _loaded;
    if (!mounted) return;
    state = change(state);
    await _repository.save(state);
  }
}

/// Rebuilt when the signed-in account changes, so one person's searches never
/// show for another person on the same phone.
final recentSearchesProvider =
    StateNotifierProvider<RecentSearchesController, List<String>>(
  (ref) => RecentSearchesController(
    ref.watch(recentSearchesRepositoryProvider),
  ),
);
