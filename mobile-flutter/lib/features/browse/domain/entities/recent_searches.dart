/// Pure rules for the customer's recent market searches, newest first.
abstract final class RecentSearches {
  static const int maxEntries = 8;
  static const int maxLength = 80;

  /// Puts [term] at the front. A repeat in any letter case moves up instead of
  /// appearing twice. Blank terms leave the list unchanged.
  static List<String> add(List<String> current, String term) {
    final normalized = _normalize(term);
    if (normalized.isEmpty) return current;
    return [
      normalized,
      ...remove(current, normalized),
    ].take(maxEntries).toList(growable: false);
  }

  static List<String> remove(List<String> current, String term) {
    final key = _normalize(term).toLowerCase();
    return current
        .where((entry) => entry.toLowerCase() != key)
        .toList(growable: false);
  }

  static String _normalize(String term) {
    final collapsed = term.trim().replaceAll(RegExp(r'\s+'), ' ');
    return collapsed.length <= maxLength
        ? collapsed
        : collapsed.substring(0, maxLength).trimRight();
  }
}
