import '../../domain/entities/tailor_studio_entities.dart';

abstract final class TailorStudioModels {
  static TailorAddress addressFromJson(Map<String, dynamic> json) {
    return TailorAddress(
      line: json['line']?.toString() ?? '',
      city: json['city']?.toString() ?? '',
      region: _optString(json['region']),
      countryCode: (json['countryCode']?.toString() ?? 'NG').toUpperCase(),
      postalCode: _optString(json['postalCode']),
    );
  }

  static Map<String, dynamic> addressToJson(TailorAddress address) {
    return {
      'line': address.line.trim(),
      'city': address.city.trim(),
      if (_optString(address.region) != null) 'region': address.region!.trim(),
      'countryCode': address.countryCode.trim().toUpperCase(),
      if (_optString(address.postalCode) != null)
        'postalCode': address.postalCode!.trim(),
    };
  }

  static SocialHandles socialHandlesFromJson(Map<String, dynamic>? json) {
    if (json == null) return SocialHandles.empty;
    return SocialHandles(
      instagram: _optString(json['instagram']),
      tikTok: _optString(json['tikTok']),
      facebook: _optString(json['facebook']),
      x: _optString(json['x']),
      website: _optString(json['website']),
    );
  }

  static Map<String, dynamic> socialHandlesToJson(SocialHandles handles) {
    return {
      'instagram': _optString(handles.instagram),
      'tikTok': _optString(handles.tikTok),
      'facebook': _optString(handles.facebook),
      'x': _optString(handles.x),
      'website': _optString(handles.website),
    };
  }

  static MediaPhoto photoFromJson(Map<String, dynamic> json) {
    return MediaPhoto(
      photoId: json['photoId']?.toString() ?? '',
      url: _optString(json['url']),
    );
  }

  static KycDocument kycDocumentFromJson(Map<String, dynamic> json) {
    return KycDocument(
      documentId: json['documentId']?.toString() ?? '',
      type: KycDocumentType.fromApi(json['type']?.toString() ?? ''),
      contentType:
          json['contentType']?.toString() ?? 'application/octet-stream',
      uploadedAtUtc:
          _parseDate(json['uploadedAtUtc']) ?? DateTime.now().toUtc(),
    );
  }

  static TailorProfile profileFromJson(Map<String, dynamic> json) {
    final photos = (json['photos'] as List? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(photoFromJson)
        .toList(growable: false);

    final kycDocs = (json['kycDocuments'] as List? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(kycDocumentFromJson)
        .toList(growable: false);

    final missing = (json['missingKycDocuments'] as List? ?? const [])
        .map((e) => KycDocumentType.fromApi(e.toString()))
        .toList(growable: false);

    return TailorProfile(
      tailorId: json['tailorId']?.toString() ?? '',
      userId: json['userId']?.toString() ?? '',
      businessName: json['businessName']?.toString() ?? '',
      bio: _optString(json['bio']),
      address: addressFromJson(
        json['address'] is Map<String, dynamic>
            ? json['address'] as Map<String, dynamic>
            : const {},
      ),
      latitude: (json['latitude'] as num?)?.toDouble() ?? 0,
      longitude: (json['longitude'] as num?)?.toDouble() ?? 0,
      priceBand: PriceBand.fromApi(json['priceBand']?.toString() ?? 'Standard'),
      leadTimeDays: (json['leadTimeDays'] as num?)?.toInt() ?? 7,
      socialHandles: socialHandlesFromJson(
        json['socialHandles'] is Map<String, dynamic>
            ? json['socialHandles'] as Map<String, dynamic>
            : null,
      ),
      businessPhone: _optString(json['businessPhone']),
      status: VerificationStatus.fromApi(json['status']?.toString() ?? 'Draft'),
      rejectionReason: _optString(json['rejectionReason']),
      photos: photos,
      kycDocuments: kycDocs,
      missingKycDocuments: missing,
      submittedAtUtc: _parseDate(json['submittedAtUtc']),
      reviewedAtUtc: _parseDate(json['reviewedAtUtc']),
    );
  }

  static Map<String, dynamic> saveProfileToJson(SaveTailorProfileInput input) {
    return {
      'businessName': input.businessName.trim(),
      if (_optString(input.bio) != null) 'bio': input.bio!.trim(),
      'address': addressToJson(input.address),
      'latitude': input.latitude,
      'longitude': input.longitude,
      'priceBand': input.priceBand.apiValue,
      'leadTimeDays': input.leadTimeDays,
      'socialHandles': socialHandlesToJson(input.socialHandles),
      if (_optString(input.businessPhone) != null)
        'businessPhone': input.businessPhone!.trim(),
    };
  }

  static PhotoUploadTicket photoUploadTicketFromJson(
    Map<String, dynamic> json,
  ) {
    return PhotoUploadTicket(
      photoId: json['photoId']?.toString() ?? '',
      uploadUrl: json['uploadUrl']?.toString() ?? '',
    );
  }

  static VideoUploadTicket videoUploadTicketFromJson(
    Map<String, dynamic> json,
  ) {
    return VideoUploadTicket(
      objectKey: json['objectKey']?.toString() ?? '',
      uploadUrl: json['uploadUrl']?.toString() ?? '',
    );
  }

  static KycUploadTicket kycUploadTicketFromJson(Map<String, dynamic> json) {
    return KycUploadTicket(
      documentId: json['documentId']?.toString() ?? '',
      type: KycDocumentType.fromApi(json['type']?.toString() ?? ''),
      uploadUrl: json['uploadUrl']?.toString() ?? '',
    );
  }

  static TailorDesign designFromJson(Map<String, dynamic> json) {
    final photos = (json['photos'] as List? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(photoFromJson)
        .toList(growable: false);

    return TailorDesign(
      designId: json['designId']?.toString() ?? '',
      tailorId: json['tailorId']?.toString() ?? '',
      title: json['title']?.toString() ?? '',
      description: _optString(json['description']),
      category: DesignCategory.fromApi(json['category']?.toString() ?? 'Other'),
      priceMinor: (json['priceMinor'] as num?)?.toInt() ?? 0,
      currency: json['currency']?.toString() ?? 'NGN',
      turnaroundDays: (json['turnaroundDays'] as num?)?.toInt() ?? 1,
      isAvailable: json['isAvailable'] != false,
      status: DesignStatus.fromApi(json['status']?.toString() ?? 'Draft'),
      photos: photos,
      videoUrl: _optString(json['videoUrl']),
      completedOrders: (json['completedOrders'] as num?)?.toInt() ?? 0,
      averageRating: (json['averageRating'] as num?)?.toDouble(),
      ratingCount: (json['ratingCount'] as num?)?.toInt() ?? 0,
      publishedAtUtc: _parseDate(json['publishedAtUtc']),
      createdAtUtc: _parseDate(json['createdAtUtc']) ?? DateTime.now().toUtc(),
      updatedAtUtc: _parseDate(json['updatedAtUtc']) ?? DateTime.now().toUtc(),
    );
  }

  static TailorDesignPage designPageFromJson(Map<String, dynamic> json) {
    final items = (json['items'] as List? ?? const [])
        .whereType<Map<String, dynamic>>()
        .map(designFromJson)
        .toList(growable: false);
    return TailorDesignPage(
      items: items,
      page: (json['page'] as num?)?.toInt() ?? 1,
      pageSize: (json['pageSize'] as num?)?.toInt() ?? 20,
      total: (json['total'] as num?)?.toInt() ?? items.length,
    );
  }

  static Map<String, dynamic> saveDesignToJson(SaveDesignInput input) {
    return {
      'title': input.title.trim(),
      if (_optString(input.description) != null)
        'description': input.description!.trim(),
      'category': input.category.apiValue,
      'priceMinor': input.priceMinor,
      'turnaroundDays': input.turnaroundDays,
      'isAvailable': input.isAvailable,
    };
  }

  static String? _optString(Object? value) {
    if (value == null) return null;
    final trimmed = value.toString().trim();
    return trimmed.isEmpty ? null : trimmed;
  }

  static DateTime? _parseDate(Object? value) {
    if (value == null) return null;
    return DateTime.tryParse(value.toString())?.toUtc();
  }
}
