enum ReviewCondition {
  excellent('Excellent', 'Matched design & great condition'),
  good('Good', 'Good condition overall'),
  fair('Fair', 'Minor issues or adjustments needed'),
  poor('Poor', 'Damaged or did not match');

  final String apiValue;
  final String description;

  const ReviewCondition(this.apiValue, this.description);

  String get shortLabel => switch (this) {
        ReviewCondition.excellent => 'Excellent condition',
        ReviewCondition.good => 'Good condition',
        ReviewCondition.fair => 'Fair — minor issues',
        ReviewCondition.poor => 'Poor / damaged',
      };

  static ReviewCondition fromApi(String? value) {
    final normalized = value?.trim().toLowerCase();
    for (final c in ReviewCondition.values) {
      if (c.apiValue.toLowerCase() == normalized) return c;
    }
    return ReviewCondition.good;
  }
}

class ReviewPhoto {
  final String photoId;
  final String? url;
  final DateTime uploadedAtUtc;

  const ReviewPhoto({
    required this.photoId,
    this.url,
    required this.uploadedAtUtc,
  });

  factory ReviewPhoto.fromJson(Map<String, dynamic> json) {
    return ReviewPhoto(
      photoId: (json['photoId'] as String?) ?? '',
      url: json['url'] as String?,
      uploadedAtUtc:
          DateTime.tryParse((json['uploadedAtUtc'] as String?) ?? '')?.toUtc() ??
              DateTime.now().toUtc(),
    );
  }
}

class DesignReview {
  final String reviewId;
  final String orderId;
  final String? designId;
  final String tailorId;
  final String customerName;
  final int rating;
  final ReviewCondition condition;
  final String? comment;
  final String status;
  final List<ReviewPhoto> photos;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const DesignReview({
    required this.reviewId,
    required this.orderId,
    this.designId,
    required this.tailorId,
    required this.customerName,
    required this.rating,
    required this.condition,
    this.comment,
    this.status = 'Published',
    this.photos = const [],
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  factory DesignReview.fromJson(Map<String, dynamic> json) {
    final rawPhotos = (json['photos'] as List<dynamic>?) ?? const [];
    return DesignReview(
      reviewId: (json['reviewId'] as String?) ?? '',
      orderId: (json['orderId'] as String?) ?? '',
      designId: json['designId'] as String?,
      tailorId: (json['tailorId'] as String?) ?? '',
      customerName: (json['customerName'] as String?) ?? 'TailorFit Customer',
      rating: (json['rating'] as num?)?.toInt() ?? 5,
      condition: ReviewCondition.fromApi(json['condition'] as String?),
      comment: json['comment'] as String?,
      status: (json['status'] as String?) ?? 'Published',
      photos: rawPhotos
          .whereType<Map<String, dynamic>>()
          .map(ReviewPhoto.fromJson)
          .toList(),
      createdAtUtc:
          DateTime.tryParse((json['createdAtUtc'] as String?) ?? '')?.toUtc() ??
              DateTime.now().toUtc(),
      updatedAtUtc:
          DateTime.tryParse((json['updatedAtUtc'] as String?) ?? '')?.toUtc() ??
              DateTime.now().toUtc(),
    );
  }
}

class DesignReviewsPage {
  final double? averageRating;
  final int reviewCount;
  final List<DesignReview> items;
  final int page;
  final int pageSize;
  final int total;

  const DesignReviewsPage({
    this.averageRating,
    this.reviewCount = 0,
    this.items = const [],
    this.page = 1,
    this.pageSize = 20,
    this.total = 0,
  });

  factory DesignReviewsPage.fromJson(Map<String, dynamic> json) {
    final rawItems = (json['items'] as List<dynamic>?) ?? const [];
    return DesignReviewsPage(
      averageRating: (json['averageRating'] as num?)?.toDouble(),
      reviewCount: (json['reviewCount'] as num?)?.toInt() ?? 0,
      items: rawItems
          .whereType<Map<String, dynamic>>()
          .map(DesignReview.fromJson)
          .toList(),
      page: (json['page'] as num?)?.toInt() ?? 1,
      pageSize: (json['pageSize'] as num?)?.toInt() ?? 20,
      total: (json['total'] as num?)?.toInt() ?? 0,
    );
  }
}
