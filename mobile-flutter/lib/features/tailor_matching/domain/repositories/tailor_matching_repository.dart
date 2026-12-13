import '../entities/tailor_matching_entities.dart';

abstract interface class TailorMatchingRepository {
  Future<TailorMatchResults> findMatches({
    required double latitude,
    required double longitude,
    TailorMatchFilter filter = const TailorMatchFilter(),
    int page = 1,
    int pageSize = 20,
  });
}

/// Resolves the customer's location pin for tailor matching: saved delivery
/// address first, falling back to device GPS. Returns null if neither is
/// available.
abstract interface class CustomerMatchLocationResolver {
  Future<CustomerMatchLocation?> resolveLocation();
}
