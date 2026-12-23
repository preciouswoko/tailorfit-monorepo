import '../../domain/repositories/recent_searches_repository.dart';
import '../datasources/recent_searches_local_datasource.dart';

class RecentSearchesRepositoryImpl implements RecentSearchesRepository {
  final RecentSearchesLocalDatasource _local;
  final String? _userId;

  const RecentSearchesRepositoryImpl(this._local, {required String? userId})
      : _userId = userId;

  @override
  Future<List<String>> load() async {
    final userId = _userId;
    if (userId == null) return const [];
    try {
      return await _local.read(userId);
    } catch (_) {
      // A convenience list: unreadable storage must never block searching.
      return const [];
    }
  }

  @override
  Future<void> save(List<String> searches) async {
    final userId = _userId;
    if (userId == null) return;
    try {
      await _local.write(userId, searches);
    } catch (_) {
      // Same as above: the search itself still runs.
    }
  }
}
