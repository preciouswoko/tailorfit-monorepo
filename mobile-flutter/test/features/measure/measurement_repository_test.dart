import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/measure/data/datasources/measurement_remote_datasource.dart';
import 'package:tailorfit_mobile/features/measure/data/repositories/measurement_repository_impl.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/services/scan_photo_capture_service.dart';

typedef _StubHandler = Response<dynamic> Function(RequestOptions options);

class _StubAdapter implements HttpClientAdapter {
  final _StubHandler handler;
  final List<RequestOptions> requests = [];

  _StubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    if (requestStream != null) {
      await requestStream.drain<void>();
    }
    final res = handler(options);
    if ((res.statusCode ?? 200) >= 400) {
      throw DioException(
        requestOptions: options,
        response: res,
        type: DioExceptionType.badResponse,
      );
    }
    return ResponseBody.fromString(
      res.data is String ? res.data as String : '',
      res.statusCode ?? 200,
    );
  }

  @override
  void close({bool force = false}) {}
}

Dio _mockDio(_StubHandler handler, List<RequestOptions> captured) {
  final dio = Dio(BaseOptions(baseUrl: 'http://test.local'));
  dio.interceptors.add(
    InterceptorsWrapper(
      onRequest: (options, interceptHandler) {
        captured.add(options);
        final res = handler(options);
        if ((res.statusCode ?? 200) >= 400) {
          interceptHandler.reject(
            DioException(
              requestOptions: options,
              response: res,
              type: DioExceptionType.badResponse,
            ),
          );
        } else {
          interceptHandler.resolve(res);
        }
      },
    ),
  );
  return dio;
}

void main() {
  group('MeasurementUnit & MeasurementFieldSpec', () {
    test('converts between cm and inches rounded to one decimal', () {
      expect(MeasurementUnit.inches.toCm(40), 101.6);
      expect(MeasurementUnit.inches.fromCm(101.6), 40.0);
      expect(MeasurementUnit.cm.formatFromCm(96.5), '96.5 cm');
      expect(MeasurementUnit.inches.formatFromCm(101.6), '40 in');
    });

    test('defines every contract measurement field with a guide', () {
      expect(MeasurementFieldSpec.all.length, 42);
      final keys = MeasurementFieldSpec.all.map((s) => s.key).toSet();
      expect(
        keys,
        containsAll([
          'neckCm',
          'shoulderCm',
          'chestCm',
          'waistCm',
          'hipsCm',
          'sleeveCm',
          'bicepCm',
          'wristCm',
          'backLengthCm',
          'topLengthCm',
          'inseamCm',
          'outseamCm',
          'thighCm',
          'kneeCm',
          'ankleCm',
          'heightCm',
        ]),
      );
      for (final spec in MeasurementFieldSpec.all) {
        expect(spec.howToMeasure.trim(), isNotEmpty);
      }
    });

    test('has the same fields as the API contract', () {
      final contract = File('../contracts/openapi.yaml').readAsStringSync();
      final schema = contract
          .split('\n    MeasurementValues:\n')[1]
          .split('\n    MeasurementSource:')[0];
      final contractKeys = RegExp(r'^ {8}(\w+Cm):', multiLine: true)
          .allMatches(schema)
          .map((m) => m.group(1)!)
          .toSet();
      expect(MeasurementFieldSpec.all.map((s) => s.key).toSet(), contractKeys);
    });

    test('every field survives a round trip through MeasurementValues', () {
      final map = {
        for (final (i, spec) in MeasurementFieldSpec.all.indexed)
          spec.key: 10.0 + i,
      };
      expect(MeasurementValues.fromMap(map).toJson(), map);
    });

    test('garments only list known fields and together cover all but height', () {
      final known = MeasurementFieldSpec.all.map((s) => s.key).toSet();
      final used = MeasuredGarment.values.expand((g) => g.fieldKeys).toSet();
      expect(known.difference(used), {'heightCm'});
      expect(used.difference(known), isEmpty);
    });
  });

  group('MeasurementRepositoryImpl — Measurements', () {
    test('loads sets, creates set, adds immutable version and reads version',
        () async {
      final captured = <RequestOptions>[];
      final dio = _mockDio((options) {
        if (options.method == 'GET' &&
            options.path == '/api/measurements/sets') {
          return Response(
            requestOptions: options,
            statusCode: 200,
            data: [
              {
                'setId': 'set-1',
                'name': 'My measurements',
                'versionCount': 2,
                'updatedAtUtc': '2026-12-07T12:00:00Z',
                'current': {
                  'versionId': 'v-2',
                  'setId': 'set-1',
                  'number': 2,
                  'source': 'Manual',
                  'isEstimate': false,
                  'values': {'chestCm': 102.0, 'waistCm': 84.5},
                  'notes': 'Relaxed fit',
                  'createdAtUtc': '2026-12-07T12:00:00Z',
                },
              },
            ],
          );
        }
        if (options.method == 'POST' &&
            options.path == '/api/measurements/sets') {
          return Response(
            requestOptions: options,
            statusCode: 201,
            data: {
              'setId': 'set-new',
              'name': 'Agbada Fit',
              'createdAtUtc': '2026-12-07T12:00:00Z',
              'updatedAtUtc': '2026-12-07T12:00:00Z',
              'current': {
                'versionId': 'v-1',
                'setId': 'set-new',
                'number': 1,
                'source': 'Manual',
                'isEstimate': false,
                'values': {'chestCm': 101.6},
                'createdAtUtc': '2026-12-07T12:00:00Z',
              },
              'versions': [
                {
                  'versionId': 'v-1',
                  'number': 1,
                  'source': 'Manual',
                  'isEstimate': false,
                  'createdAtUtc': '2026-12-07T12:00:00Z',
                },
              ],
            },
          );
        }
        if (options.method == 'POST' &&
            options.path == '/api/measurements/sets/set-1/versions') {
          return Response(
            requestOptions: options,
            statusCode: 201,
            data: {
              'versionId': 'v-3',
              'setId': 'set-1',
              'number': 3,
              'source': 'Manual',
              'isEstimate': false,
              'values': {'chestCm': 103.0},
              'createdAtUtc': '2026-12-07T13:00:00Z',
            },
          );
        }
        if (options.method == 'GET' &&
            options.path == '/api/measurements/sets/set-1/versions/1') {
          return Response(
            requestOptions: options,
            statusCode: 200,
            data: {
              'versionId': 'v-1',
              'setId': 'set-1',
              'number': 1,
              'source': 'Scan',
              'isEstimate': true,
              'values': {'chestCm': 100.5},
              'scanId': 'scan-1',
              'createdAtUtc': '2026-12-06T12:00:00Z',
            },
          );
        }
        return Response(requestOptions: options, statusCode: 404);
      }, captured);

      final repo = MeasurementRepositoryImpl(MeasurementRemoteDatasource(dio));

      final sets = await repo.getSets();
      expect(sets.length, 1);
      expect(sets.first.current.values.chestCm, 102.0);
      expect(sets.first.versionCount, 2);

      final created = await repo.createSet(
        name: 'Agbada Fit',
        values: const MeasurementValues(chestCm: 101.6),
      );
      expect(created.setId, 'set-new');
      expect(captured.last.data, {
        'values': {'chestCm': 101.6},
        'relationship': 'Self',
        'name': 'Agbada Fit',
      });

      final added = await repo.addVersion(
        setId: 'set-1',
        values: const MeasurementValues(chestCm: 103.0),
      );
      expect(added.number, 3);

      final v1 = await repo.getVersion(setId: 'set-1', number: 1);
      expect(v1.source, MeasurementSource.scan);
      expect(v1.isEstimate, isTrue);
    });
  });

  group('MeasurementRepositoryImpl — Consents, Scans & NDPA photo cleanup', () {
    test('checks and grants BodyScanProcessing consent and maps 428', () async {
      final captured = <RequestOptions>[];
      final dio = _mockDio((options) {
        if (options.method == 'GET' && options.path == '/api/users/me') {
          return Response(
            requestOptions: options,
            statusCode: 200,
            data: {
              'id': 'u-1',
              'consents': [
                {
                  'purpose': 'BodyScanProcessing',
                  'policyVersion': '2026-12-03',
                  'grantedAtUtc': '2026-12-07T10:00:00Z',
                },
              ],
            },
          );
        }
        if (options.method == 'POST' &&
            options.path == '/api/users/me/consents') {
          return Response(
            requestOptions: options,
            statusCode: 200,
            data: {
              'purpose': 'BodyScanProcessing',
              'policyVersion': '2026-12-03',
              'grantedAtUtc': '2026-12-07T10:05:00Z',
            },
          );
        }
        if (options.method == 'POST' && options.path == '/api/scans') {
          return Response(
            requestOptions: options,
            statusCode: 428,
            data: {
              'error': 'Consent to body-scan processing is required first.',
            },
          );
        }
        return Response(requestOptions: options, statusCode: 404);
      }, captured);

      final repo = MeasurementRepositoryImpl(MeasurementRemoteDatasource(dio));
      expect(await repo.hasCurrentBodyScanConsent(), isTrue);

      final granted = await repo.grantBodyScanConsent();
      expect(granted.isCurrentBodyScanConsent, isTrue);

      await expectLater(
        repo.createScan(heightCm: 175),
        throwsA(isA<PreconditionRequiredFailure>()),
      );
    });

    test('deletes local temp photos after pre-signed upload even on failure',
        () async {
      final tempDir = await Directory.systemTemp.createTemp('tf_scan_test_');
      addTearDown(() async {
        if (await tempDir.exists()) {
          await tempDir.delete(recursive: true);
        }
      });

      final frontFile = File('${tempDir.path}/front.jpg');
      final sideFile = File('${tempDir.path}/side.jpg');
      await frontFile.writeAsBytes([0xFF, 0xD8, 0xFF, 0xD9]);
      await sideFile.writeAsBytes([0xFF, 0xD8, 0xFF, 0xD9]);

      final uploadAdapter = _StubAdapter((options) {
        if (options.path.contains('side-fail')) {
          return Response(requestOptions: options, statusCode: 500);
        }
        return Response(requestOptions: options, statusCode: 200);
      });
      final uploadDio = Dio()..httpClientAdapter = uploadAdapter;

      final repo = MeasurementRepositoryImpl(
        MeasurementRemoteDatasource(Dio(), uploadDio: uploadDio),
      );

      final frontPhoto = CapturedScanPhoto(
        pose: ScanPhotoPose.front,
        tempFilePath: frontFile.path,
      );
      final sidePhoto = CapturedScanPhoto(
        pose: ScanPhotoPose.side,
        tempFilePath: sideFile.path,
      );

      await expectLater(
        repo.uploadScanPhotosAndCleanUp(
          frontUploadUrl: 'https://r2.example.com/front-ok',
          sideUploadUrl: 'https://r2.example.com/side-fail',
          frontPhoto: frontPhoto,
          sidePhoto: sidePhoto,
        ),
        throwsA(isA<ServerFailure>()),
      );

      // NDPA: both temporary files must be deleted even when upload fails.
      expect(await frontFile.exists(), isFalse);
      expect(await sideFile.exists(), isFalse);
      expect(frontPhoto.isDeleted, isTrue);
      expect(sidePhoto.isDeleted, isTrue);
      expect(
        uploadAdapter.requests.first.headers[Headers.contentTypeHeader],
        'image/jpeg',
      );
    });
  });
}
