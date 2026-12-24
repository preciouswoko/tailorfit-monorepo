import 'dart:typed_data';

import '../../../browse/domain/entities/catalogue_entities.dart';

export '../../../browse/domain/entities/catalogue_entities.dart'
    show DesignCategory, MediaPhoto, PriceBand;

/// Verification status of a tailor profile (`VerificationStatus` in OpenAPI).
enum VerificationStatus {
  draft('Draft', 'Draft'),
  pending('Pending', 'Under review'),
  verified('Verified', 'Verified'),
  rejected('Rejected', 'Changes needed');

  final String apiValue;
  final String label;

  const VerificationStatus(this.apiValue, this.label);

  bool get canEditKyc =>
      this == VerificationStatus.draft || this == VerificationStatus.rejected;

  static VerificationStatus fromApi(String raw) {
    for (final value in VerificationStatus.values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return VerificationStatus.draft;
  }
}

/// KYC document categories (`KycDocumentType` in OpenAPI).
enum KycDocumentType {
  governmentId(
    'GovernmentId',
    'Government ID',
    requiredForSubmit: true,
    maxCount: 2,
    helperText: 'Passport, national ID, or driver licence (up to 2).',
  ),
  businessRegistration(
    'BusinessRegistration',
    'Business Registration',
    requiredForSubmit: false,
    maxCount: 2,
    helperText: 'Optional, e.g. CAC certificate (up to 2).',
  ),
  portfolio(
    'Portfolio',
    'Portfolio',
    requiredForSubmit: true,
    maxCount: 5,
    helperText: 'Photos or PDFs of your past work (up to 5).',
  );

  final String apiValue;
  final String displayName;
  final bool requiredForSubmit;
  final int maxCount;
  final String helperText;

  const KycDocumentType(
    this.apiValue,
    this.displayName, {
    required this.requiredForSubmit,
    required this.maxCount,
    required this.helperText,
  });

  static KycDocumentType fromApi(String raw) {
    for (final value in KycDocumentType.values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return KycDocumentType.portfolio;
  }
}

/// Design lifecycle state (`DesignStatus` in OpenAPI).
enum DesignStatus {
  draft('Draft', 'Draft'),
  published('Published', 'Published'),
  archived('Archived', 'Archived');

  final String apiValue;
  final String displayName;

  const DesignStatus(this.apiValue, this.displayName);

  static DesignStatus fromApi(String raw) {
    for (final value in DesignStatus.values) {
      if (value.apiValue.toLowerCase() == raw.trim().toLowerCase()) {
        return value;
      }
    }
    return DesignStatus.draft;
  }
}

class TailorAddress {
  final String line;
  final String city;
  final String? region;
  final String countryCode;
  final String? postalCode;

  const TailorAddress({
    required this.line,
    required this.city,
    this.region,
    required this.countryCode,
    this.postalCode,
  });

  bool sameAs(TailorAddress other) {
    String norm(String? v) => (v ?? '').trim();
    return norm(line) == norm(other.line) &&
        norm(city) == norm(other.city) &&
        norm(region) == norm(other.region) &&
        norm(countryCode).toUpperCase() ==
            norm(other.countryCode).toUpperCase() &&
        norm(postalCode) == norm(other.postalCode);
  }
}

class SocialHandles {
  final String? instagram;
  final String? tikTok;
  final String? facebook;
  final String? x;
  final String? website;

  const SocialHandles({
    this.instagram,
    this.tikTok,
    this.facebook,
    this.x,
    this.website,
  });

  static const empty = SocialHandles();

  bool get isEmpty =>
      (instagram == null || instagram!.trim().isEmpty) &&
      (tikTok == null || tikTok!.trim().isEmpty) &&
      (facebook == null || facebook!.trim().isEmpty) &&
      (x == null || x!.trim().isEmpty) &&
      (website == null || website!.trim().isEmpty);
}

class KycDocument {
  final String documentId;
  final KycDocumentType type;
  final String contentType;
  final DateTime uploadedAtUtc;

  const KycDocument({
    required this.documentId,
    required this.type,
    required this.contentType,
    required this.uploadedAtUtc,
  });

  bool get isPdf => contentType.toLowerCase() == 'application/pdf';
}

class TailorProfile {
  static const int maxShowcasePhotos = 12;

  final String tailorId;
  final String userId;
  final String businessName;
  final String? bio;
  final TailorAddress address;
  final double latitude;
  final double longitude;
  final PriceBand priceBand;
  final int leadTimeDays;
  final SocialHandles socialHandles;

  /// Shop phone in E.164 form, or null. Riders call it at handovers.
  final String? businessPhone;
  final VerificationStatus status;
  final String? rejectionReason;
  final List<MediaPhoto> photos;
  final List<KycDocument> kycDocuments;
  final List<KycDocumentType> missingKycDocuments;
  final DateTime? submittedAtUtc;
  final DateTime? reviewedAtUtc;

  const TailorProfile({
    required this.tailorId,
    required this.userId,
    required this.businessName,
    this.bio,
    required this.address,
    required this.latitude,
    required this.longitude,
    required this.priceBand,
    required this.leadTimeDays,
    required this.socialHandles,
    this.businessPhone,
    required this.status,
    this.rejectionReason,
    required this.photos,
    required this.kycDocuments,
    required this.missingKycDocuments,
    this.submittedAtUtc,
    this.reviewedAtUtc,
  });

  bool get canSubmitForReview =>
      status.canEditKyc && missingKycDocuments.isEmpty;

  bool get hasReachedPhotoLimit => photos.length >= maxShowcasePhotos;

  List<KycDocument> documentsOfType(KycDocumentType type) =>
      kycDocuments.where((d) => d.type == type).toList(growable: false);

  /// Backend returns a Verified tailor to Pending if business name or address changes.
  bool willResetVerification(SaveTailorProfileInput next) {
    if (status != VerificationStatus.verified) return false;
    final nameChanged = businessName.trim() != next.businessName.trim();
    final addressChanged = !address.sameAs(next.address);
    return nameChanged || addressChanged;
  }
}

class SaveTailorProfileInput {
  final String businessName;
  final String? bio;
  final TailorAddress address;
  final double latitude;
  final double longitude;
  final PriceBand priceBand;
  final int leadTimeDays;
  final SocialHandles socialHandles;
  final String? businessPhone;

  const SaveTailorProfileInput({
    required this.businessName,
    this.bio,
    required this.address,
    required this.latitude,
    required this.longitude,
    required this.priceBand,
    required this.leadTimeDays,
    required this.socialHandles,
    this.businessPhone,
  });
}

class PhotoUploadTicket {
  final String photoId;
  final String uploadUrl;

  const PhotoUploadTicket({
    required this.photoId,
    required this.uploadUrl,
  });
}

class VideoUploadTicket {
  final String objectKey;
  final String uploadUrl;

  const VideoUploadTicket({
    required this.objectKey,
    required this.uploadUrl,
  });
}

class KycUploadTicket {
  final String documentId;
  final KycDocumentType type;
  final String uploadUrl;

  const KycUploadTicket({
    required this.documentId,
    required this.type,
    required this.uploadUrl,
  });
}

class TailorDesign {
  static const int maxActiveDesigns = 200;
  static const int maxPhotosPerDesign = 4;
  static const int minPriceNaira = 100;
  static const int maxPriceNaira = 100000000;
  static const int minTurnaroundDays = 1;
  static const int maxTurnaroundDays = 120;

  final String designId;
  final String tailorId;
  final String title;
  final String? description;
  final DesignCategory category;
  final int priceMinor;
  final String currency;
  final int turnaroundDays;
  final bool isAvailable;
  final DesignStatus status;
  final List<MediaPhoto> photos;
  final String? videoUrl;
  final int completedOrders;
  final double? averageRating;
  final int ratingCount;
  final DateTime? publishedAtUtc;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const TailorDesign({
    required this.designId,
    required this.tailorId,
    required this.title,
    this.description,
    required this.category,
    required this.priceMinor,
    required this.currency,
    required this.turnaroundDays,
    required this.isAvailable,
    required this.status,
    required this.photos,
    this.videoUrl,
    required this.completedOrders,
    this.averageRating,
    required this.ratingCount,
    this.publishedAtUtc,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });

  bool get isPublished => status == DesignStatus.published;
  bool get isDraft => status == DesignStatus.draft;
  bool get hasReachedPhotoLimit => photos.length >= maxPhotosPerDesign;
  bool get hasVideo => videoUrl != null && videoUrl!.trim().isNotEmpty;
  String? get coverPhotoUrl => photos.isNotEmpty ? photos.first.url : null;
}

class TailorDesignPage {
  final List<TailorDesign> items;
  final int page;
  final int pageSize;
  final int total;

  const TailorDesignPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

class SaveDesignInput {
  final String title;
  final String? description;
  final DesignCategory category;
  final int priceMinor;
  final int turnaroundDays;
  final bool isAvailable;

  const SaveDesignInput({
    required this.title,
    this.description,
    required this.category,
    required this.priceMinor,
    required this.turnaroundDays,
    required this.isAvailable,
  });
}

class PickedUploadFile {
  final Uint8List bytes;
  final String contentType;
  final String fileName;

  const PickedUploadFile({
    required this.bytes,
    required this.contentType,
    required this.fileName,
  });
}

class ShopCoordinates {
  final double latitude;
  final double longitude;

  const ShopCoordinates({
    required this.latitude,
    required this.longitude,
  });
}

/// Notifications whose titles indicate a tailor KYC verification update.
abstract final class TailorVerificationNotifications {
  static const String verifiedTitle = "You're verified";
  static const String rejectedTitle = 'Verification needs changes';

  static bool isVerificationTitle(String? title) {
    if (title == null || title.trim().isEmpty) return false;
    final lower = title.trim().toLowerCase();
    return lower == verifiedTitle.toLowerCase() ||
        lower == rejectedTitle.toLowerCase() ||
        lower.contains('verif') ||
        lower.contains('kyc');
  }
}
