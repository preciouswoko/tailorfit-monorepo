import '../../../design_ideas/domain/entities/design_idea_entities.dart';

enum CustomRequestStatus {
  draft('Draft', 'Draft'),
  open('Open', 'Open for quotes'),
  awarded('Awarded', 'Tailor chosen'),
  closed('Closed', 'Closed'),
  expired('Expired', 'Expired');

  final String apiValue;
  final String label;

  const CustomRequestStatus(this.apiValue, this.label);

  static CustomRequestStatus fromApi(String? raw) {
    final normalized = raw?.trim().toLowerCase();
    for (final v in values) {
      if (v.apiValue.toLowerCase() == normalized) return v;
    }
    return CustomRequestStatus.open;
  }
}

enum CustomQuoteStatus {
  submitted('Submitted', 'Available'),
  selected('Selected', 'Chosen'),
  declined('Declined', 'Not selected'),
  withdrawn('Withdrawn', 'Withdrawn');

  final String apiValue;
  final String label;

  const CustomQuoteStatus(this.apiValue, this.label);

  static CustomQuoteStatus fromApi(String? raw) {
    final normalized = raw?.trim().toLowerCase();
    for (final v in values) {
      if (v.apiValue.toLowerCase() == normalized) return v;
    }
    return CustomQuoteStatus.submitted;
  }
}

class CustomRequestPhoto {
  final String photoId;
  final String? url;
  final DateTime createdAtUtc;

  const CustomRequestPhoto({
    required this.photoId,
    this.url,
    required this.createdAtUtc,
  });

  static CustomRequestPhoto fromJson(Map<String, dynamic> json) =>
      CustomRequestPhoto(
        photoId: json['photoId']?.toString() ?? '',
        url: json['url']?.toString(),
        createdAtUtc:
            DateTime.tryParse(json['createdAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
      );
}

class CustomRequestQuote {
  final String quoteId;
  final String requestId;
  final String tailorId;
  final String tailorBusinessName;
  final String tailorCity;
  final String? tailorCoverPhotoUrl;
  final double? tailorAverageRating;
  final int tailorRatingCount;
  final int tailorCompletedOrders;
  final double? distanceKm;
  final int priceMinor;
  final String currency;
  final int turnaroundDays;
  final String description;
  final CustomQuoteStatus status;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const CustomRequestQuote({
    required this.quoteId,
    required this.requestId,
    required this.tailorId,
    required this.tailorBusinessName,
    required this.tailorCity,
    this.tailorCoverPhotoUrl,
    this.tailorAverageRating,
    required this.tailorRatingCount,
    required this.tailorCompletedOrders,
    this.distanceKm,
    required this.priceMinor,
    required this.currency,
    required this.turnaroundDays,
    required this.description,
    required this.status,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  static CustomRequestQuote fromJson(Map<String, dynamic> json) =>
      CustomRequestQuote(
        quoteId: json['quoteId']?.toString() ?? '',
        requestId: json['requestId']?.toString() ?? '',
        tailorId: json['tailorId']?.toString() ?? '',
        tailorBusinessName: json['tailorBusinessName']?.toString() ?? '',
        tailorCity: json['tailorCity']?.toString() ?? '',
        tailorCoverPhotoUrl: json['tailorCoverPhotoUrl']?.toString(),
        tailorAverageRating: (json['tailorAverageRating'] as num?)?.toDouble(),
        tailorRatingCount: (json['tailorRatingCount'] as num?)?.toInt() ?? 0,
        tailorCompletedOrders:
            (json['tailorCompletedOrders'] as num?)?.toInt() ?? 0,
        distanceKm: (json['distanceKm'] as num?)?.toDouble(),
        priceMinor: (json['priceMinor'] as num?)?.toInt() ?? 0,
        currency: json['currency']?.toString() ?? 'NGN',
        turnaroundDays: (json['turnaroundDays'] as num?)?.toInt() ?? 1,
        description: json['description']?.toString() ?? '',
        status: CustomQuoteStatus.fromApi(json['status']?.toString()),
        createdAtUtc:
            DateTime.tryParse(json['createdAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
        updatedAtUtc:
            DateTime.tryParse(json['updatedAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
      );
}

class CustomRequestSummary {
  final String requestId;
  final String title;
  final String? category;
  final bool hasMaterial;
  final String city;
  final String countryCode;
  final String? neededBy;
  final CustomRequestStatus status;
  final String? coverPhotoUrl;
  final int quoteCount;
  final int matchedTailorCount;
  final String? selectedQuoteId;
  final String? orderId;
  final DateTime? expiresAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const CustomRequestSummary({
    required this.requestId,
    required this.title,
    this.category,
    required this.hasMaterial,
    required this.city,
    required this.countryCode,
    this.neededBy,
    required this.status,
    this.coverPhotoUrl,
    required this.quoteCount,
    required this.matchedTailorCount,
    this.selectedQuoteId,
    this.orderId,
    this.expiresAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  static CustomRequestSummary fromJson(Map<String, dynamic> json) =>
      CustomRequestSummary(
        requestId: json['requestId']?.toString() ?? '',
        title: json['title']?.toString() ?? '',
        category: json['category']?.toString(),
        hasMaterial: json['hasMaterial'] as bool? ?? false,
        city: json['city']?.toString() ?? '',
        countryCode: json['countryCode']?.toString() ?? '',
        neededBy: json['neededBy']?.toString(),
        status: CustomRequestStatus.fromApi(json['status']?.toString()),
        coverPhotoUrl: json['coverPhotoUrl']?.toString(),
        quoteCount: (json['quoteCount'] as num?)?.toInt() ?? 0,
        matchedTailorCount: (json['matchedTailorCount'] as num?)?.toInt() ?? 0,
        selectedQuoteId: json['selectedQuoteId']?.toString(),
        orderId: json['orderId']?.toString(),
        expiresAtUtc: json['expiresAtUtc'] != null
            ? DateTime.tryParse(json['expiresAtUtc'].toString())
            : null,
        createdAtUtc:
            DateTime.tryParse(json['createdAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
        updatedAtUtc:
            DateTime.tryParse(json['updatedAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
      );
}

class CustomRequestDetail {
  final String requestId;
  final String title;
  final String description;
  final String? category;
  final bool hasMaterial;
  final String city;
  final String countryCode;
  final String? neededBy;
  final CustomRequestStatus status;
  final int matchedTailorCount;
  final String? selectedQuoteId;
  final String? orderId;
  final double? distanceKm;
  final List<CustomRequestPhoto> photos;
  final List<CustomRequestQuote> quotes;

  /// The design chosen in design ideas (T38), when the request has one.
  final DesignSpec? designSpec;
  final DateTime? expiresAtUtc;
  final DateTime? publishedAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const CustomRequestDetail({
    required this.requestId,
    required this.title,
    required this.description,
    this.category,
    required this.hasMaterial,
    required this.city,
    required this.countryCode,
    this.neededBy,
    required this.status,
    required this.matchedTailorCount,
    this.selectedQuoteId,
    this.orderId,
    this.distanceKm,
    required this.photos,
    required this.quotes,
    this.designSpec,
    this.expiresAtUtc,
    this.publishedAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  static CustomRequestDetail fromJson(Map<String, dynamic> json) =>
      CustomRequestDetail(
        requestId: json['requestId']?.toString() ?? '',
        title: json['title']?.toString() ?? '',
        description: json['description']?.toString() ?? '',
        category: json['category']?.toString(),
        hasMaterial: json['hasMaterial'] as bool? ?? false,
        city: json['city']?.toString() ?? '',
        countryCode: json['countryCode']?.toString() ?? '',
        neededBy: json['neededBy']?.toString(),
        status: CustomRequestStatus.fromApi(json['status']?.toString()),
        matchedTailorCount: (json['matchedTailorCount'] as num?)?.toInt() ?? 0,
        selectedQuoteId: json['selectedQuoteId']?.toString(),
        orderId: json['orderId']?.toString(),
        distanceKm: (json['distanceKm'] as num?)?.toDouble(),
        photos: ((json['photos'] as List<dynamic>?) ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(CustomRequestPhoto.fromJson)
            .toList(),
        quotes: ((json['quotes'] as List<dynamic>?) ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(CustomRequestQuote.fromJson)
            .toList(),
        designSpec: DesignSpec.tryParse(json['designSpec']),
        expiresAtUtc: json['expiresAtUtc'] != null
            ? DateTime.tryParse(json['expiresAtUtc'].toString())
            : null,
        publishedAtUtc: json['publishedAtUtc'] != null
            ? DateTime.tryParse(json['publishedAtUtc'].toString())
            : null,
        createdAtUtc:
            DateTime.tryParse(json['createdAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
        updatedAtUtc:
            DateTime.tryParse(json['updatedAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
      );
}

class TailorCustomRequestItem {
  final String requestId;
  final String title;
  final String description;
  final String? category;
  final bool hasMaterial;
  final String city;
  final String countryCode;
  final double distanceKm;
  final String? neededBy;
  final CustomRequestStatus status;
  final String? coverPhotoUrl;
  final int photoCount;
  final bool hasQuoted;
  final CustomRequestQuote? myQuote;
  final DateTime? expiresAtUtc;
  final DateTime publishedAtUtc;

  const TailorCustomRequestItem({
    required this.requestId,
    required this.title,
    required this.description,
    this.category,
    required this.hasMaterial,
    required this.city,
    required this.countryCode,
    required this.distanceKm,
    this.neededBy,
    required this.status,
    this.coverPhotoUrl,
    required this.photoCount,
    required this.hasQuoted,
    this.myQuote,
    this.expiresAtUtc,
    required this.publishedAtUtc,
  });

  static TailorCustomRequestItem fromJson(Map<String, dynamic> json) =>
      TailorCustomRequestItem(
        requestId: json['requestId']?.toString() ?? '',
        title: json['title']?.toString() ?? '',
        description: json['description']?.toString() ?? '',
        category: json['category']?.toString(),
        hasMaterial: json['hasMaterial'] as bool? ?? false,
        city: json['city']?.toString() ?? '',
        countryCode: json['countryCode']?.toString() ?? '',
        distanceKm: (json['distanceKm'] as num?)?.toDouble() ?? 0,
        neededBy: json['neededBy']?.toString(),
        status: CustomRequestStatus.fromApi(json['status']?.toString()),
        coverPhotoUrl: json['coverPhotoUrl']?.toString(),
        photoCount: (json['photoCount'] as num?)?.toInt() ?? 0,
        hasQuoted: json['hasQuoted'] as bool? ?? false,
        myQuote: json['myQuote'] is Map<String, dynamic>
            ? CustomRequestQuote.fromJson(
                json['myQuote'] as Map<String, dynamic>,
              )
            : null,
        expiresAtUtc: json['expiresAtUtc'] != null
            ? DateTime.tryParse(json['expiresAtUtc'].toString())
            : null,
        publishedAtUtc:
            DateTime.tryParse(json['publishedAtUtc']?.toString() ?? '') ??
                DateTime.now().toUtc(),
      );
}

class CustomRequestPage {
  final List<CustomRequestSummary> items;
  final int page;
  final int pageSize;
  final int total;

  const CustomRequestPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class TailorCustomRequestBoardPage {
  final List<TailorCustomRequestItem> items;
  final int page;
  final int pageSize;
  final int total;

  const TailorCustomRequestBoardPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class PublishCustomRequestResult {
  final CustomRequestDetail request;
  final double searchedRadiusKm;
  final bool widened;

  const PublishCustomRequestResult({
    required this.request,
    required this.searchedRadiusKm,
    required this.widened,
  });
}

class CreateCustomRequestInput {
  final String title;
  final String description;
  final String? category;
  final bool hasMaterial;
  final String? neededBy;
  final double latitude;
  final double longitude;
  final String city;
  final String countryCode;

  /// A design chosen in design ideas (T38); saved on the request as its spec.
  final String? designIdeaId;

  const CreateCustomRequestInput({
    required this.title,
    required this.description,
    this.category,
    required this.hasMaterial,
    this.neededBy,
    required this.latitude,
    required this.longitude,
    required this.city,
    required this.countryCode,
    this.designIdeaId,
  });

  Map<String, dynamic> toJson() => <String, dynamic>{
        'title': title.trim(),
        'description': description.trim(),
        if (category != null && category!.trim().isNotEmpty)
          'category': category!.trim(),
        'hasMaterial': hasMaterial,
        if (neededBy != null && neededBy!.trim().isNotEmpty)
          'neededBy': neededBy!.trim(),
        'latitude': latitude,
        'longitude': longitude,
        'city': city.trim(),
        'countryCode': countryCode.trim().toUpperCase(),
        if (designIdeaId != null) 'designIdeaId': designIdeaId,
      };
}

class SubmitCustomQuoteInput {
  final String description;
  final int turnaroundDays;
  final int priceMinor;

  const SubmitCustomQuoteInput({
    required this.description,
    required this.turnaroundDays,
    required this.priceMinor,
  });

  Map<String, dynamic> toJson() => <String, dynamic>{
        'description': description.trim(),
        'turnaroundDays': turnaroundDays,
        'priceMinor': priceMinor,
      };
}

class CustomRequestPhotoUploadSlot {
  final String photoId;
  final String uploadUrl;

  const CustomRequestPhotoUploadSlot({
    required this.photoId,
    required this.uploadUrl,
  });
}

/// Passed to `/customer/orders/new` when the customer picks a tailor's quote.
class CustomQuoteCheckoutArgs {
  final String customQuoteId;
  final String title;

  /// Finds the tailor's vouchers at checkout.
  final String? tailorId;
  final String tailorBusinessName;
  final int priceMinor;
  final int turnaroundDays;
  final bool hasMaterial;

  const CustomQuoteCheckoutArgs({
    required this.customQuoteId,
    required this.title,
    this.tailorId,
    required this.tailorBusinessName,
    required this.priceMinor,
    required this.turnaroundDays,
    required this.hasMaterial,
  });
}
