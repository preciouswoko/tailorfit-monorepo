import '../../../browse/domain/entities/catalogue_entities.dart';

/// Resolved coordinates used to query `GET /api/tailors/matches`.
class CustomerMatchLocation {
  final double latitude;
  final double longitude;
  final String label;
  final bool fromSavedAddress;

  const CustomerMatchLocation({
    required this.latitude,
    required this.longitude,
    required this.label,
    required this.fromSavedAddress,
  });
}

/// Filter options for custom-order tailor matching.
class TailorMatchFilter {
  final DesignCategory? category;
  final PriceBand? priceBand;
  final DateTime? neededBy;

  const TailorMatchFilter({
    this.category,
    this.priceBand,
    this.neededBy,
  });

  bool get hasActiveFilters =>
      category != null || priceBand != null || neededBy != null;

  TailorMatchFilter copyWith({
    DesignCategory? category,
    bool clearCategory = false,
    PriceBand? priceBand,
    bool clearPriceBand = false,
    DateTime? neededBy,
    bool clearNeededBy = false,
  }) {
    return TailorMatchFilter(
      category: clearCategory ? null : (category ?? this.category),
      priceBand: clearPriceBand ? null : (priceBand ?? this.priceBand),
      neededBy: clearNeededBy ? null : (neededBy ?? this.neededBy),
    );
  }
}

/// One ranked verified tailor returned by `GET /api/tailors/matches`.
/// Never contains street address or coordinates.
class TailorMatch {
  final String tailorId;
  final String businessName;
  final String city;
  final String countryCode;
  final PriceBand priceBand;
  final int leadTimeDays;
  final String? coverPhotoUrl;
  final double distanceKm;
  final double? averageRating;
  final int ratingCount;
  final int completedOrders;
  final double score;
  final bool matchedCategory;

  const TailorMatch({
    required this.tailorId,
    required this.businessName,
    required this.city,
    required this.countryCode,
    required this.priceBand,
    required this.leadTimeDays,
    this.coverPhotoUrl,
    required this.distanceKm,
    this.averageRating,
    required this.ratingCount,
    required this.completedOrders,
    required this.score,
    required this.matchedCategory,
  });

  String get distanceLabel => '${distanceKm.toStringAsFixed(1)} km away';

  String get leadTimeLabel =>
      'Usually ready in $leadTimeDays ${leadTimeDays == 1 ? 'day' : 'days'}';
}

/// Paginated match results plus radius-widening metadata from `GET /api/tailors/matches`.
class TailorMatchResults {
  final List<TailorMatch> items;
  final int page;
  final int pageSize;
  final int total;
  final double searchedRadiusKm;
  final bool widened;

  const TailorMatchResults({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
    required this.searchedRadiusKm,
    required this.widened,
  });

  bool get hasMore => page * pageSize < total;

  String get searchedRadiusLabel {
    if (searchedRadiusKm == searchedRadiusKm.roundToDouble()) {
      return '${searchedRadiusKm.round()}';
    }
    return searchedRadiusKm.toStringAsFixed(1);
  }
}

/// Formats a local or UTC date as `YYYY-MM-DD` for `neededBy`.
String formatIsoDate(DateTime date) {
  final y = date.year.toString().padLeft(4, '0');
  final m = date.month.toString().padLeft(2, '0');
  final d = date.day.toString().padLeft(2, '0');
  return '$y-$m-$d';
}
