import '../../domain/entities/catalogue_entities.dart';

abstract final class CatalogueModels {
  static MediaPhoto photoFromJson(Map<String, dynamic> json) {
    return MediaPhoto(
      photoId: json['photoId'] as String,
      url: json['url'] as String?,
    );
  }

  static DesignSummary designSummaryFromJson(Map<String, dynamic> json) {
    return DesignSummary(
      designId: json['designId'] as String,
      tailorId: json['tailorId'] as String,
      tailorBusinessName: json['tailorBusinessName'] as String,
      tailorCity: json['tailorCity'] as String,
      tailorCountryCode: json['tailorCountryCode'] as String,
      title: json['title'] as String,
      category: DesignCategory.fromApi(json['category'] as String),
      priceMinor: (json['priceMinor'] as num).toInt(),
      currency: (json['currency'] as String?) ?? 'NGN',
      turnaroundDays: (json['turnaroundDays'] as num).toInt(),
      isAvailable: json['isAvailable'] == true,
      coverPhotoUrl: json['coverPhotoUrl'] as String?,
      completedOrders: (json['completedOrders'] as num?)?.toInt() ?? 0,
      averageRating: (json['averageRating'] as num?)?.toDouble(),
      ratingCount: (json['ratingCount'] as num?)?.toInt() ?? 0,
      hasVideo: json['hasVideo'] == true,
    );
  }

  static PagedResult<DesignSummary> designSummaryPageFromJson(
    Map<String, dynamic> json,
  ) {
    final items = (json['items'] as List<dynamic>? ?? const [])
        .map((e) => designSummaryFromJson(e as Map<String, dynamic>))
        .toList();
    return PagedResult<DesignSummary>(
      items: items,
      page: (json['page'] as num?)?.toInt() ?? 1,
      pageSize: (json['pageSize'] as num?)?.toInt() ?? 20,
      total: (json['total'] as num?)?.toInt() ?? items.length,
    );
  }

  static DesignDetail designDetailFromJson(Map<String, dynamic> json) {
    final photos = (json['photos'] as List<dynamic>? ?? const [])
        .map((e) => photoFromJson(e as Map<String, dynamic>))
        .toList();
    return DesignDetail(
      designId: json['designId'] as String,
      tailorId: json['tailorId'] as String,
      tailorBusinessName: json['tailorBusinessName'] as String,
      tailorCity: json['tailorCity'] as String,
      tailorCountryCode: json['tailorCountryCode'] as String,
      title: json['title'] as String,
      category: DesignCategory.fromApi(json['category'] as String),
      priceMinor: (json['priceMinor'] as num).toInt(),
      currency: (json['currency'] as String?) ?? 'NGN',
      turnaroundDays: (json['turnaroundDays'] as num).toInt(),
      isAvailable: json['isAvailable'] == true,
      coverPhotoUrl: json['coverPhotoUrl'] as String?,
      completedOrders: (json['completedOrders'] as num?)?.toInt() ?? 0,
      averageRating: (json['averageRating'] as num?)?.toDouble(),
      ratingCount: (json['ratingCount'] as num?)?.toInt() ?? 0,
      hasVideo: json['hasVideo'] == true ||
          ((json['videoUrl'] as String?)?.trim().isNotEmpty ?? false),
      description: json['description'] as String?,
      photos: photos,
      videoUrl: json['videoUrl'] as String?,
    );
  }

  static TailorSummary tailorSummaryFromJson(Map<String, dynamic> json) {
    return TailorSummary(
      tailorId: json['tailorId'] as String,
      businessName: json['businessName'] as String,
      city: json['city'] as String,
      region: json['region'] as String?,
      countryCode: json['countryCode'] as String,
      priceBand: PriceBand.fromApi(json['priceBand'] as String),
      leadTimeDays: (json['leadTimeDays'] as num).toInt(),
      coverPhotoUrl: json['coverPhotoUrl'] as String?,
    );
  }

  static PagedResult<TailorSummary> tailorSummaryPageFromJson(
    Map<String, dynamic> json,
  ) {
    final items = (json['items'] as List<dynamic>? ?? const [])
        .map((e) => tailorSummaryFromJson(e as Map<String, dynamic>))
        .toList();
    return PagedResult<TailorSummary>(
      items: items,
      page: (json['page'] as num?)?.toInt() ?? 1,
      pageSize: (json['pageSize'] as num?)?.toInt() ?? 20,
      total: (json['total'] as num?)?.toInt() ?? items.length,
    );
  }

  static TailorPublicProfile tailorPublicProfileFromJson(
    Map<String, dynamic> json,
  ) {
    final photos = (json['photos'] as List<dynamic>? ?? const [])
        .map((e) => photoFromJson(e as Map<String, dynamic>))
        .toList();
    return TailorPublicProfile(
      tailorId: json['tailorId'] as String,
      businessName: json['businessName'] as String,
      bio: json['bio'] as String?,
      city: json['city'] as String,
      region: json['region'] as String?,
      countryCode: json['countryCode'] as String,
      priceBand: PriceBand.fromApi(json['priceBand'] as String),
      leadTimeDays: (json['leadTimeDays'] as num).toInt(),
      photos: photos,
    );
  }
}
