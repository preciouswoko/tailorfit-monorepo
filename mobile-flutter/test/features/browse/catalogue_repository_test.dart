import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/utils/currency_formatter.dart';
import 'package:tailorfit_mobile/features/browse/data/datasources/catalogue_remote_datasource.dart';
import 'package:tailorfit_mobile/features/browse/data/repositories/catalogue_repository_impl.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';

typedef _Handler = Future<ResponseBody> Function(RequestOptions options);

class _FakeAdapter implements HttpClientAdapter {
  final _Handler handler;
  _FakeAdapter(this.handler);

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

ResponseBody _json(int statusCode, Object body) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

Map<String, dynamic> _designSummaryJson({
  String id = 'des-1',
  String title = 'Royal Agbada',
  int priceMinor = 4500000,
  bool isAvailable = true,
}) =>
    {
      'designId': id,
      'tailorId': 't-1',
      'tailorBusinessName': 'Aso Oke Atelier',
      'tailorCity': 'Lagos',
      'tailorCountryCode': 'NG',
      'title': title,
      'category': 'Agbada',
      'priceMinor': priceMinor,
      'currency': 'NGN',
      'turnaroundDays': 10,
      'isAvailable': isAvailable,
      'coverPhotoUrl': null,
      'completedOrders': 14,
      'averageRating': 4.8,
      'ratingCount': 9,
    };

void main() {
  group('CurrencyFormatter', () {
    test('formats kobo minor units into naira with thousands separators', () {
      expect(CurrencyFormatter.formatNaira(0), '₦0');
      expect(CurrencyFormatter.formatNaira(10000), '₦100');
      expect(CurrencyFormatter.formatNaira(4500000), '₦45,000');
      expect(CurrencyFormatter.formatNaira(4500050), '₦45,000.50');
      expect(CurrencyFormatter.formatNaira(125000000), '₦1,250,000');
    });
  });

  group('CatalogueRepositoryImpl', () {
    test('calls all 6 browse endpoints with contract query parameters',
        () async {
      final calls = <String>[];
      Map<String, dynamic>? capturedSearchQuery;

      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        calls.add('${options.method} ${options.path}');
        if (options.path == '/api/designs/best-sellers') {
          return _json(200, {
            'items': [_designSummaryJson()],
            'page': 1,
            'pageSize': 10,
            'total': 1,
          });
        }
        if (options.path == '/api/designs') {
          capturedSearchQuery = Map<String, dynamic>.from(
            options.queryParameters,
          );
          return _json(200, {
            'items': [_designSummaryJson(id: 'des-2', title: 'Gold Kaftan')],
            'page': 1,
            'pageSize': 20,
            'total': 25,
          });
        }
        if (options.path == '/api/designs/des-1') {
          return _json(200, {
            ..._designSummaryJson(),
            'description': 'Hand-embroidered ceremonial Agbada.',
            'photos': [
              {'photoId': 'p-1', 'url': null},
            ],
          });
        }
        if (options.path == '/api/tailors') {
          return _json(200, {
            'items': [
              {
                'tailorId': 't-1',
                'businessName': 'Aso Oke Atelier',
                'city': 'Lagos',
                'region': 'Lagos State',
                'countryCode': 'NG',
                'priceBand': 'Premium',
                'leadTimeDays': 7,
                'coverPhotoUrl': null,
              },
            ],
            'page': 1,
            'pageSize': 20,
            'total': 1,
          });
        }
        if (options.path == '/api/tailors/t-1') {
          return _json(200, {
            'tailorId': 't-1',
            'businessName': 'Aso Oke Atelier',
            'bio': 'Bespoke menswear in Lekki.',
            'city': 'Lagos',
            'region': 'Lagos State',
            'countryCode': 'NG',
            'priceBand': 'Premium',
            'leadTimeDays': 7,
            'photos': [
              {'photoId': 'tp-1', 'url': null},
            ],
          });
        }
        if (options.path == '/api/tailors/t-1/designs') {
          return _json(200, {
            'items': [_designSummaryJson(isAvailable: false)],
            'page': 1,
            'pageSize': 20,
            'total': 1,
          });
        }
        return _json(404, {'error': 'Not found'});
      });

      final repo = CatalogueRepositoryImpl(CatalogueRemoteDatasource(dio));

      final best = await repo.getBestSellers(
        category: DesignCategory.agbada,
        pageSize: 10,
      );
      expect(best.items.first.title, 'Royal Agbada');

      final searched = await repo.searchDesigns(
        filter: const DesignSearchFilter(
          search: 'Kaftan',
          category: DesignCategory.kaftan,
          city: 'Lagos',
          minPriceMinor: 2000000,
          maxPriceMinor: 10000000,
          maxTurnaroundDays: 14,
          includeUnavailable: true,
          sort: DesignSort.priceLow,
        ),
      );
      expect(searched.hasMore, isTrue);
      expect(capturedSearchQuery?['search'], 'Kaftan');
      expect(capturedSearchQuery?['category'], 'Kaftan');
      expect(capturedSearchQuery?['city'], 'Lagos');
      expect(capturedSearchQuery?['minPrice'], 2000000);
      expect(capturedSearchQuery?['maxPrice'], 10000000);
      expect(capturedSearchQuery?['maxTurnaroundDays'], 14);
      expect(capturedSearchQuery?['includeUnavailable'], true);
      expect(capturedSearchQuery?['sort'], 'priceLow');

      final detail = await repo.getDesignDetail('des-1');
      expect(detail.description, 'Hand-embroidered ceremonial Agbada.');
      expect(detail.photos, hasLength(1));

      final tailors = await repo.getTailors();
      expect(tailors.items.first.priceBand, PriceBand.premium);

      final profile = await repo.getTailorProfile('t-1');
      expect(profile.bio, 'Bespoke menswear in Lekki.');

      final tailorDesigns = await repo.getTailorDesigns('t-1');
      expect(tailorDesigns.items.first.isAvailable, isFalse);

      expect(calls, [
        'GET /api/designs/best-sellers',
        'GET /api/designs',
        'GET /api/designs/des-1',
        'GET /api/tailors',
        'GET /api/tailors/t-1',
        'GET /api/tailors/t-1/designs',
      ]);
    });

    test('maps 404 to NotFoundFailure', () async {
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter(
        (_) async => _json(404, {'error': 'Design not found.'}),
      );
      final repo = CatalogueRepositoryImpl(CatalogueRemoteDatasource(dio));

      await expectLater(
        () => repo.getDesignDetail('missing'),
        throwsA(isA<NotFoundFailure>()),
      );
    });
  });
}
