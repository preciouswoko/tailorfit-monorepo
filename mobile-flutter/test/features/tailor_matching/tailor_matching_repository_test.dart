import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/tailor_matching/data/datasources/tailor_matching_remote_datasource.dart';
import 'package:tailorfit_mobile/features/tailor_matching/data/repositories/tailor_matching_repository_impl.dart';
import 'package:tailorfit_mobile/features/tailor_matching/domain/entities/tailor_matching_entities.dart';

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

ResponseBody _jsonResponse(Map<String, dynamic> body, {int statusCode = 200}) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );
}

void main() {
  group('TailorMatchingRepositoryImpl', () {
    test('sends filters as query parameters and parses TailorMatchResults',
        () async {
      RequestOptions? captured;
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter((options) async {
          captured = options;
          return _jsonResponse({
            'items': [
              {
                'tailorId': 'TLR-1',
                'businessName': 'Lagos Couture',
                'city': 'Lagos',
                'countryCode': 'NG',
                'priceBand': 'Premium',
                'leadTimeDays': 10,
                'coverPhotoUrl': 'https://cdn.test/cover.jpg',
                'distanceKm': 2.4,
                'averageRating': 4.8,
                'ratingCount': 14,
                'completedOrders': 22,
                'score': 91.5,
                'matchedCategory': true,
              },
            ],
            'page': 1,
            'pageSize': 20,
            'total': 1,
            'searchedRadiusKm': 40.0,
            'widened': true,
          });
        });

      final repo =
          TailorMatchingRepositoryImpl(TailorMatchingRemoteDatasource(dio));
      final results = await repo.findMatches(
        latitude: 6.4474,
        longitude: 3.4723,
        filter: TailorMatchFilter(
          category: DesignCategory.agbada,
          priceBand: PriceBand.premium,
          neededBy: DateTime(2027, 2, 15),
        ),
        page: 1,
        pageSize: 20,
      );

      expect(captured!.path, '/api/tailors/matches');
      expect(captured!.queryParameters['latitude'], 6.4474);
      expect(captured!.queryParameters['longitude'], 3.4723);
      expect(captured!.queryParameters['category'], 'Agbada');
      expect(captured!.queryParameters['priceBand'], 'Premium');
      expect(captured!.queryParameters['neededBy'], '2027-02-15');
      expect(captured!.queryParameters['page'], 1);
      expect(captured!.queryParameters['pageSize'], 20);

      expect(results.widened, isTrue);
      expect(results.searchedRadiusKm, 40.0);
      expect(results.total, 1);
      final match = results.items.single;
      expect(match.tailorId, 'TLR-1');
      expect(match.businessName, 'Lagos Couture');
      expect(match.priceBand, PriceBand.premium);
      expect(match.distanceLabel, '2.4 km away');
      expect(match.leadTimeLabel, 'Usually ready in 10 days');
      expect(match.averageRating, 4.8);
      expect(match.ratingCount, 14);
      expect(match.matchedCategory, isTrue);
    });

    test('maps 400 validation response to ValidationFailure', () async {
      final dio = Dio()
        ..httpClientAdapter = _StubAdapter(
          (_) async => _jsonResponse(
            {'error': 'neededBy cannot be in the past.'},
            statusCode: 400,
          ),
        );

      final repo =
          TailorMatchingRepositoryImpl(TailorMatchingRemoteDatasource(dio));
      await expectLater(
        repo.findMatches(latitude: 6.45, longitude: 3.39),
        throwsA(
          isA<ValidationFailure>().having(
            (e) => e.message,
            'message',
            'neededBy cannot be in the past.',
          ),
        ),
      );
    });
  });
}
