abstract interface class RecentSearchesRepository {
  Future<List<String>> load();
  Future<void> save(List<String> searches);
}
