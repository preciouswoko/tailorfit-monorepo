import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/tailor_studio/data/datasources/tailor_studio_remote_datasource.dart';
import 'package:tailorfit_mobile/features/tailor_studio/data/repositories/tailor_studio_repository_impl.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/services/tailor_media_and_location_service.dart';

class _StubAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions options) handler;

  _StubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) =>
      handler(options);

  @override
  void close({bool force = false}) {}
}

ResponseBody _jsonResponse(Object body, {int statusCode = 200}) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

Map<String, dynamic> _sampleProfileJson({
  String status = 'Draft',
  List<String> missingKyc = const ['GovernmentId', 'Portfolio'],
  String? rejectionReason,
}) {
  return {
    'tailorId': 't-1',
    'userId': 'u-1',
    'businessName': 'Atelier Ade',
    'bio': 'Bespoke tailoring',
    'address': {
      'line': '12 Broad Street',
      'city': 'Abuja',
      'region': 'FCT',
      'countryCode': 'NG',
      'postalCode': '900001',
    },
    'latitude': 9.05785,
    'longitude': 7.49508,
    'priceBand': 'Premium',
    'leadTimeDays': 10,
    'socialHandles': {
      'instagram': 'atelier_ade',
      'tikTok': 'atelier_ade_tt',
      'facebook': null,
      'x': null,
      'website': 'https://atelierade.example',
    },
    'status': status,
    'rejectionReason': rejectionReason,
    'photos': [
      {'photoId': 'p-1', 'url': 'https://r2.example/p-1.jpg'},
    ],
    'kycDocuments': [
      {
        'documentId': 'doc-1',
        'type': 'GovernmentId',
        'contentType': 'application/pdf',
        'uploadedAtUtc': '2026-12-09T10:00:00Z',
      },
    ],
    'missingKycDocuments': missingKyc,
    'submittedAtUtc': status == 'Pending' ? '2026-12-09T12:00:00Z' : null,
    'reviewedAtUtc': null,
  };
}

Map<String, dynamic> _sampleDesignJson({
  String status = 'Draft',
  int photoCount = 1,
}) {
  return {
    'designId': 'd-1',
    'tailorId': 't-1',
    'title': 'Royal Silk Skirt & Blouse',
    'description': 'Hand-finished silk',
    'category': 'SkirtAndBlouse',
    'priceMinor': 4500000,
    'currency': 'NGN',
    'turnaroundDays': 7,
    'isAvailable': true,
    'status': status,
    'photos': List.generate(
      photoCount,
      (i) => {'photoId': 'dp-${i + 1}', 'url': 'https://r2.example/dp-$i.jpg'},
    ),
    'completedOrders': 14,
    'averageRating': 4.8,
    'ratingCount': 9,
    'publishedAtUtc': status == 'Published' ? '2026-12-09T11:00:00Z' : null,
    'createdAtUtc': '2026-12-08T10:00:00Z',
    'updatedAtUtc': '2026-12-09T11:00:00Z',
  };
}

void main() {
  test('getMyProfile returns null on 404 and parses full profile on 200',
      () async {
    var call = 0;
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      call++;
      if (call == 1) {
        return _jsonResponse({'error': 'Not found'}, statusCode: 404);
      }
      return _jsonResponse(
          _sampleProfileJson(status: 'Rejected', rejectionReason: 'Blurry ID'));
    });

    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));
    expect(await repo.getMyProfile(), isNull);

    final profile = await repo.getMyProfile();
    expect(profile, isNotNull);
    expect(profile!.businessName, 'Atelier Ade');
    expect(profile.socialHandles.tikTok, 'atelier_ade_tt');
    expect(profile.status, VerificationStatus.rejected);
    expect(profile.rejectionReason, 'Blurry ID');
    expect(
      profile.missingKycDocuments,
      [KycDocumentType.governmentId, KycDocumentType.portfolio],
    );
  });

  test('saveMyProfile always sends socialHandles in PUT body', () async {
    Map<String, dynamic>? sentBody;
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      sentBody = options.data as Map<String, dynamic>;
      return _jsonResponse(_sampleProfileJson());
    });

    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));
    await repo.saveMyProfile(
      const SaveTailorProfileInput(
        businessName: 'Atelier Ade',
        bio: 'Bespoke',
        address: TailorAddress(
          line: '12 Broad Street',
          city: 'Abuja',
          region: 'FCT',
          countryCode: 'ng',
        ),
        latitude: 9.05785,
        longitude: 7.49508,
        priceBand: PriceBand.premium,
        leadTimeDays: 10,
        socialHandles: SocialHandles(
          instagram: '@atelier_ade',
          tikTok: '@atelier_ade_tt',
        ),
      ),
    );

    expect(sentBody?['address']['countryCode'], 'NG');
    expect(sentBody?['socialHandles']['instagram'], '@atelier_ade');
    expect(sentBody?['socialHandles']['tikTok'], '@atelier_ade_tt');
  });

  test('business phone is sent when set, left out when empty, and parsed back',
      () async {
    final sent = <Map<String, dynamic>>[];
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      sent.add(options.data as Map<String, dynamic>);
      return _jsonResponse({
        ..._sampleProfileJson(),
        'businessPhone': '+2348015550002',
      });
    });
    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));

    SaveTailorProfileInput input(String? phone) => SaveTailorProfileInput(
          businessName: 'Atelier Ade',
          address: const TailorAddress(
            line: '12 Broad Street',
            city: 'Abuja',
            countryCode: 'NG',
          ),
          latitude: 9.05,
          longitude: 7.49,
          priceBand: PriceBand.standard,
          leadTimeDays: 7,
          socialHandles: const SocialHandles(),
          businessPhone: phone,
        );

    final saved = await repo.saveMyProfile(input(' +234 801 555 0002 '));
    await repo.saveMyProfile(input('  '));

    expect(sent[0]['businessPhone'], '+234 801 555 0002');
    expect(sent[1].containsKey('businessPhone'), isFalse);
    expect(saved.businessPhone, '+2348015550002');
  });

  test(
      'uploadKycDocument sends exact Content-Type on unauthenticated presigned PUT',
      () async {
    RequestOptions? apiReq;
    RequestOptions? uploadReq;

    final dio = Dio(
      BaseOptions(
        baseUrl: 'https://api.example',
        headers: {'Authorization': 'Bearer secret-token'},
      ),
    );
    dio.httpClientAdapter = _StubAdapter((options) async {
      apiReq = options;
      return _jsonResponse(
        {
          'documentId': 'doc-99',
          'type': 'GovernmentId',
          'uploadUrl': 'https://r2.example/kyc/doc-99.pdf',
        },
        statusCode: 201,
      );
    });

    final uploadDio = Dio();
    uploadDio.httpClientAdapter = _StubAdapter((options) async {
      uploadReq = options;
      return ResponseBody.fromString('', 200);
    });

    final repo = TailorStudioRepositoryImpl(
      TailorStudioRemoteDatasource(dio, uploadDio: uploadDio),
    );
    await repo.uploadKycDocument(
      type: KycDocumentType.governmentId,
      file: PickedUploadFile(
        bytes: Uint8List.fromList([1, 2, 3, 4]),
        contentType: 'application/pdf',
        fileName: 'passport.pdf',
      ),
    );

    expect(apiReq?.path, '/api/tailors/me/kyc-documents');
    expect(apiReq?.data, {
      'type': 'GovernmentId',
      'contentType': 'application/pdf',
    });
    expect(uploadReq?.uri.toString(), 'https://r2.example/kyc/doc-99.pdf');
    expect(uploadReq?.contentType, 'application/pdf');
    expect(uploadReq?.headers.containsKey('Authorization'), isFalse);
  });

  test('upload endpoints map HTTP 503 to friendly uploads-unavailable message',
      () async {
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((_) async {
      return _jsonResponse(
        {'error': 'Photo storage is not configured'},
        statusCode: 503,
      );
    });

    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));
    await expectLater(
      repo.uploadShowcasePhoto(
        PickedUploadFile(
          bytes: Uint8List.fromList([9, 8, 7]),
          contentType: 'image/jpeg',
          fileName: 'shop.jpg',
        ),
      ),
      throwsA(
        isA<ServerFailure>()
            .having((f) => f.statusCode, 'statusCode', 503)
            .having(
              (f) => f.message,
              'message',
              'Uploads are unavailable right now, try again later.',
            ),
      ),
    );
  });

  test('submitKyc maps 400 to ValidationFailure and 409 to ConflictFailure',
      () async {
    var status = 400;
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((_) async {
      return _jsonResponse(
        {
          'error':
              status == 400 ? 'Missing Portfolio document.' : 'Already Pending.'
        },
        statusCode: status,
      );
    });

    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));
    await expectLater(
      repo.submitKyc(),
      throwsA(isA<ValidationFailure>()),
    );

    status = 409;
    await expectLater(
      repo.submitKyc(),
      throwsA(isA<ConflictFailure>()),
    );
  });

  test('catalogue endpoints parse designs and send SaveDesignRequest in kobo',
      () async {
    Map<String, dynamic>? createdPayload;
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example'));
    dio.httpClientAdapter = _StubAdapter((options) async {
      if (options.method == 'GET' &&
          options.path == '/api/tailors/me/designs') {
        return _jsonResponse({
          'items': [_sampleDesignJson(status: 'Published')],
          'page': 1,
          'pageSize': 20,
          'total': 1,
        });
      }
      if (options.method == 'POST' &&
          options.path == '/api/tailors/me/designs') {
        createdPayload = options.data as Map<String, dynamic>;
        return _jsonResponse(_sampleDesignJson(), statusCode: 201);
      }
      if (options.method == 'POST' && options.path.endsWith('/publish')) {
        return _jsonResponse(_sampleDesignJson(status: 'Published'));
      }
      return ResponseBody.fromString('', 204);
    });

    final repo = TailorStudioRepositoryImpl(TailorStudioRemoteDatasource(dio));
    final page = await repo.getMyDesigns(status: DesignStatus.published);
    expect(page.items.length, 1);
    expect(page.items.first.category, DesignCategory.skirtAndBlouse);
    expect(page.items.first.category.displayName, 'Skirt & Blouse');
    expect(page.items.first.completedOrders, 14);
    expect(page.items.first.averageRating, 4.8);

    final created = await repo.createDesign(
      const SaveDesignInput(
        title: 'Royal Silk Skirt & Blouse',
        category: DesignCategory.skirtAndBlouse,
        priceMinor: 4500000,
        turnaroundDays: 7,
        isAvailable: true,
      ),
    );
    expect(createdPayload?['category'], 'SkirtAndBlouse');
    expect(createdPayload?['priceMinor'], 4500000);
    expect(created.isDraft, isTrue);

    final published = await repo.publishDesign('d-1');
    expect(published.isPublished, isTrue);
  });

  test('willResetVerification flags Verified name or address edits only', () {
    const verified = TailorProfile(
      tailorId: 't-1',
      userId: 'u-1',
      businessName: 'Atelier Ade',
      bio: 'Old bio',
      address: TailorAddress(
        line: '12 Broad St',
        city: 'Abuja',
        countryCode: 'NG',
      ),
      latitude: 9.05,
      longitude: 7.49,
      priceBand: PriceBand.standard,
      leadTimeDays: 7,
      socialHandles: SocialHandles.empty,
      status: VerificationStatus.verified,
      photos: [],
      kycDocuments: [],
      missingKycDocuments: [],
    );

    const sameIdentity = SaveTailorProfileInput(
      businessName: 'Atelier Ade',
      bio: 'Updated bio',
      address: TailorAddress(
        line: '12 Broad St',
        city: 'Abuja',
        countryCode: 'NG',
      ),
      latitude: 9.05,
      longitude: 7.49,
      priceBand: PriceBand.premium,
      leadTimeDays: 14,
      socialHandles: SocialHandles.empty,
    );
    expect(verified.willResetVerification(sameIdentity), isFalse);

    const renamed = SaveTailorProfileInput(
      businessName: 'Atelier Ade Couture',
      address: TailorAddress(
        line: '12 Broad St',
        city: 'Abuja',
        countryCode: 'NG',
      ),
      latitude: 9.05,
      longitude: 7.49,
      priceBand: PriceBand.standard,
      leadTimeDays: 7,
      socialHandles: SocialHandles.empty,
    );
    expect(verified.willResetVerification(renamed), isTrue);
  });

  test('detectImageContentType uses magic bytes and refuses unsupported types',
      () {
    final jpegBytes = Uint8List.fromList([0xFF, 0xD8, 0xFF, 0xE0]);
    final webpBytes = Uint8List.fromList([
      0x52,
      0x49,
      0x46,
      0x46,
      0x00,
      0x00,
      0x00,
      0x00,
      0x57,
      0x45,
      0x42,
      0x50,
    ]);
    final gifBytes = Uint8List.fromList([0x47, 0x49, 0x46, 0x38, 0x39, 0x61]);

    // Android re-encoded JPEG keeping a .webp extension
    expect(
      DeviceStudioFilePickerService.detectImageContentType(
        fileName: 'photo.webp',
        bytes: jpegBytes,
      ),
      'image/jpeg',
    );
    // WebP allowed for showcase/designs, rejected for KYC
    expect(
      DeviceStudioFilePickerService.detectImageContentType(
        fileName: 'photo.webp',
        bytes: webpBytes,
        allowWebp: true,
      ),
      'image/webp',
    );
    expect(
      () => DeviceStudioFilePickerService.detectImageContentType(
        fileName: 'id.webp',
        bytes: webpBytes,
        allowWebp: false,
      ),
      throwsA(isA<ValidationFailure>()),
    );
    // Unsupported formats (e.g. GIF/HEIC) are refused instead of mislabeled JPEG
    expect(
      () => DeviceStudioFilePickerService.detectImageContentType(
        fileName: 'anim.gif',
        bytes: gifBytes,
      ),
      throwsA(isA<ValidationFailure>()),
    );
  });

  test(
      'uploadDesignVideo sends exact Content-Type on unauthenticated presigned PUT',
      () async {
    RequestOptions? apiReq;
    RequestOptions? uploadReq;

    final dio = Dio(
      BaseOptions(
        baseUrl: 'https://api.example',
        headers: {'Authorization': 'Bearer secret-token'},
      ),
    );
    dio.httpClientAdapter = _StubAdapter((options) async {
      apiReq = options;
      return _jsonResponse(
        {
          'objectKey': 'designs/d-1/video-1.mp4',
          'uploadUrl': 'https://r2.example/designs/d-1/video-1.mp4',
        },
        statusCode: 201,
      );
    });

    final uploadDio = Dio();
    uploadDio.httpClientAdapter = _StubAdapter((options) async {
      uploadReq = options;
      return ResponseBody.fromString('', 200);
    });

    final repo = TailorStudioRepositoryImpl(
      TailorStudioRemoteDatasource(dio, uploadDio: uploadDio),
    );
    await repo.uploadDesignVideo(
      designId: 'd-1',
      file: PickedUploadFile(
        bytes: Uint8List.fromList([0, 0, 0, 24]),
        contentType: 'video/mp4',
        fileName: 'showcase.mp4',
      ),
    );

    expect(apiReq?.path, '/api/tailors/me/designs/d-1/video');
    expect(apiReq?.data, {'contentType': 'video/mp4'});
    expect(uploadReq?.uri.toString(),
        'https://r2.example/designs/d-1/video-1.mp4');
    expect(uploadReq?.contentType, 'video/mp4');
    expect(uploadReq?.headers.containsKey('Authorization'), isFalse);
  });

  test('detectVideoContentType accepts MP4/MOV/WebM and refuses AVI', () {
    expect(
      DeviceStudioFilePickerService.detectVideoContentType(
        fileName: 'clip.mp4',
      ),
      'video/mp4',
    );
    expect(
      DeviceStudioFilePickerService.detectVideoContentType(
        fileName: 'clip.MOV',
      ),
      'video/quicktime',
    );
    expect(
      DeviceStudioFilePickerService.detectVideoContentType(
        fileName: 'clip.webm',
      ),
      'video/webm',
    );
    expect(
      () => DeviceStudioFilePickerService.detectVideoContentType(
        fileName: 'clip.avi',
      ),
      throwsA(isA<ValidationFailure>()),
    );
  });
}
