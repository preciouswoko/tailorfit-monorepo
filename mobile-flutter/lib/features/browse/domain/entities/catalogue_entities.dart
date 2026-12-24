/// Design categories defined in `contracts/openapi.yaml` (`DesignCategory`).
enum DesignCategory {
  agbada('Agbada', 'Agbada'),
  kaftan('Kaftan', 'Kaftan'),
  senator('Senator', 'Senator'),
  suit('Suit', 'Suit'),
  shirt('Shirt', 'Shirt'),
  trousers('Trousers', 'Trousers'),
  dress('Dress', 'Dress'),
  gown('Gown', 'Gown'),
  skirtAndBlouse('SkirtAndBlouse', 'Skirt & Blouse'),
  bridal('Bridal', 'Bridal'),
  kids('Kids', 'Kids'),
  other('Other', 'Other');

  final String apiValue;
  final String displayName;

  const DesignCategory(this.apiValue, this.displayName);

  static DesignCategory fromApi(String raw) {
    for (final value in DesignCategory.values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return DesignCategory.other;
  }
}

/// Sort options for `GET /api/designs` in `contracts/openapi.yaml`.
enum DesignSort {
  newest('newest', 'Newest'),
  priceLow('priceLow', 'Price: Low to High'),
  priceHigh('priceHigh', 'Price: High to Low'),
  bestSelling('bestSelling', 'Best Selling');

  final String apiValue;
  final String displayLabel;

  const DesignSort(this.apiValue, this.displayLabel);
}

/// Price bands defined in `contracts/openapi.yaml` (`PriceBand`).
enum PriceBand {
  budget('Budget', 'Budget'),
  standard('Standard', 'Standard'),
  premium('Premium', 'Premium');

  final String apiValue;
  final String displayLabel;

  const PriceBand(this.apiValue, this.displayLabel);

  static PriceBand fromApi(String raw) {
    for (final value in PriceBand.values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return PriceBand.standard;
  }
}

class MediaPhoto {
  final String photoId;
  final String? url;

  const MediaPhoto({required this.photoId, this.url});
}

class DesignSummary {
  final String designId;
  final String tailorId;
  final String tailorBusinessName;
  final String tailorCity;
  final String tailorCountryCode;
  final String title;
  final DesignCategory category;
  final int priceMinor;
  final String currency;
  final int turnaroundDays;
  final bool isAvailable;
  final String? coverPhotoUrl;
  final int completedOrders;
  final double? averageRating;
  final int ratingCount;
  final bool hasVideo;

  const DesignSummary({
    required this.designId,
    required this.tailorId,
    required this.tailorBusinessName,
    required this.tailorCity,
    required this.tailorCountryCode,
    required this.title,
    required this.category,
    required this.priceMinor,
    required this.currency,
    required this.turnaroundDays,
    required this.isAvailable,
    this.coverPhotoUrl,
    required this.completedOrders,
    this.averageRating,
    required this.ratingCount,
    this.hasVideo = false,
  });
}

class DesignDetail extends DesignSummary {
  final String? description;
  final List<MediaPhoto> photos;
  final String? videoUrl;

  const DesignDetail({
    required super.designId,
    required super.tailorId,
    required super.tailorBusinessName,
    required super.tailorCity,
    required super.tailorCountryCode,
    required super.title,
    required super.category,
    required super.priceMinor,
    required super.currency,
    required super.turnaroundDays,
    required super.isAvailable,
    super.coverPhotoUrl,
    required super.completedOrders,
    super.averageRating,
    required super.ratingCount,
    super.hasVideo = false,
    this.description,
    required this.photos,
    this.videoUrl,
  });

  bool get hasPlayableVideo =>
      videoUrl != null && videoUrl!.trim().isNotEmpty;

  List<String?> get galleryUrls {
    final urls = photos
        .map((p) => p.url)
        .where((u) => u != null && u.trim().isNotEmpty)
        .toList();
    if (urls.isNotEmpty) return urls;
    if (coverPhotoUrl != null && coverPhotoUrl!.trim().isNotEmpty) {
      return [coverPhotoUrl];
    }
    return const [null];
  }
}

class TailorSummary {
  final String tailorId;
  final String businessName;
  final String city;
  final String? region;
  final String countryCode;
  final PriceBand priceBand;
  final int leadTimeDays;
  final String? coverPhotoUrl;

  const TailorSummary({
    required this.tailorId,
    required this.businessName,
    required this.city,
    this.region,
    required this.countryCode,
    required this.priceBand,
    required this.leadTimeDays,
    this.coverPhotoUrl,
  });

  String get locationLabel {
    final parts = [
      city,
      if (region != null && region!.trim().isNotEmpty) region!.trim(),
      countryCode,
    ];
    return parts.join(', ');
  }
}

class TailorPublicProfile {
  final String tailorId;
  final String businessName;
  final String? bio;
  final String city;
  final String? region;
  final String countryCode;
  final PriceBand priceBand;
  final int leadTimeDays;
  final List<MediaPhoto> photos;

  const TailorPublicProfile({
    required this.tailorId,
    required this.businessName,
    this.bio,
    required this.city,
    this.region,
    required this.countryCode,
    required this.priceBand,
    required this.leadTimeDays,
    required this.photos,
  });

  String get locationLabel {
    final parts = [
      city,
      if (region != null && region!.trim().isNotEmpty) region!.trim(),
      countryCode,
    ];
    return parts.join(', ');
  }
}

class PagedResult<T> {
  final List<T> items;
  final int page;
  final int pageSize;
  final int total;

  const PagedResult({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class DesignSearchFilter {
  final String? search;
  final DesignCategory? category;
  final String? city;
  final String? countryCode;
  final int? minPriceMinor;
  final int? maxPriceMinor;
  final int? maxTurnaroundDays;
  final bool includeUnavailable;
  final DesignSort sort;

  const DesignSearchFilter({
    this.search,
    this.category,
    this.city,
    this.countryCode,
    this.minPriceMinor,
    this.maxPriceMinor,
    this.maxTurnaroundDays,
    this.includeUnavailable = false,
    this.sort = DesignSort.newest,
  });

  bool get hasActiveFilters =>
      (search != null && search!.trim().isNotEmpty) ||
      category != null ||
      (city != null && city!.trim().isNotEmpty) ||
      (countryCode != null && countryCode!.trim().isNotEmpty) ||
      minPriceMinor != null ||
      maxPriceMinor != null ||
      maxTurnaroundDays != null ||
      includeUnavailable ||
      sort != DesignSort.newest;

  DesignSearchFilter copyWith({
    String? search,
    bool clearSearch = false,
    DesignCategory? category,
    bool clearCategory = false,
    String? city,
    bool clearCity = false,
    String? countryCode,
    bool clearCountryCode = false,
    int? minPriceMinor,
    bool clearMinPrice = false,
    int? maxPriceMinor,
    bool clearMaxPrice = false,
    int? maxTurnaroundDays,
    bool clearMaxTurnaroundDays = false,
    bool? includeUnavailable,
    DesignSort? sort,
  }) {
    return DesignSearchFilter(
      search: clearSearch ? null : (search ?? this.search),
      category: clearCategory ? null : (category ?? this.category),
      city: clearCity ? null : (city ?? this.city),
      countryCode: clearCountryCode ? null : (countryCode ?? this.countryCode),
      minPriceMinor:
          clearMinPrice ? null : (minPriceMinor ?? this.minPriceMinor),
      maxPriceMinor:
          clearMaxPrice ? null : (maxPriceMinor ?? this.maxPriceMinor),
      maxTurnaroundDays: clearMaxTurnaroundDays
          ? null
          : (maxTurnaroundDays ?? this.maxTurnaroundDays),
      includeUnavailable: includeUnavailable ?? this.includeUnavailable,
      sort: sort ?? this.sort,
    );
  }

  Map<String, dynamic> toQueryParameters({
    required int page,
    required int pageSize,
  }) {
    final params = <String, dynamic>{
      'page': page,
      'pageSize': pageSize,
      'sort': sort.apiValue,
    };
    final q = search?.trim();
    if (q != null && q.isNotEmpty) params['search'] = q;
    if (category != null) params['category'] = category!.apiValue;
    final c = city?.trim();
    if (c != null && c.isNotEmpty) params['city'] = c;
    final cc = countryCode?.trim().toUpperCase();
    if (cc != null && cc.length == 2) params['countryCode'] = cc;
    if (minPriceMinor != null) params['minPrice'] = minPriceMinor;
    if (maxPriceMinor != null) params['maxPrice'] = maxPriceMinor;
    if (maxTurnaroundDays != null) {
      params['maxTurnaroundDays'] = maxTurnaroundDays;
    }
    if (includeUnavailable) params['includeUnavailable'] = true;
    return params;
  }
}

class TailorSearchFilter {
  final String? city;
  final String? countryCode;
  final PriceBand? priceBand;

  const TailorSearchFilter({
    this.city,
    this.countryCode,
    this.priceBand,
  });

  Map<String, dynamic> toQueryParameters({
    required int page,
    required int pageSize,
  }) {
    final params = <String, dynamic>{
      'page': page,
      'pageSize': pageSize,
    };
    final c = city?.trim();
    if (c != null && c.isNotEmpty) params['city'] = c;
    final cc = countryCode?.trim().toUpperCase();
    if (cc != null && cc.length == 2) params['countryCode'] = cc;
    if (priceBand != null) params['priceBand'] = priceBand!.apiValue;
    return params;
  }
}

/// A catalogue design the customer chose in their fabric design ideas (T38),
/// passed to checkout so the order keeps the choice as its design spec.
class DesignIdeaOrderArgs {
  final DesignDetail design;
  final String designIdeaId;

  const DesignIdeaOrderArgs({required this.design, required this.designIdeaId});
}
