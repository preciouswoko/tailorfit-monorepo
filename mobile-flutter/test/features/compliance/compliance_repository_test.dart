import 'dart:convert';
import 'dart:typed_data';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/constants/api_paths.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/compliance/data/datasources/compliance_remote_datasource.dart';
import 'package:tailorfit_mobile/features/compliance/data/repositories/compliance_repository_impl.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';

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

void main() {
  group('ComplianceRepositoryImpl', () {
    test('getMyStatus parses due diligence level, next of kin, and guarantors',
        () async {
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        expect(options.path, ApiPaths.complianceMe);
        return _json(200, {
          'userId': 'u-1',
          'role': 'Rider',
          'level': 'Basic',
          'missing': ['At least 1 verified guarantor'],
          'nextOfKin': {
            'fullName': 'Chinedu Okafor',
            'relationship': 'Brother',
            'phoneNumber': '+2348012345678',
            'address': '14 Admiralty Way, Lagos',
          },
          'guarantors': [
            {
              'id': 'g-1',
              'fullName': 'Tunde Adeyemi',
              'phoneNumber': '+2348099999999',
              'email': 'tunde@example.com',
              'address': '22 Allen Ave',
              'occupation': 'Engineer',
              'relationship': 'Uncle',
              'idType': 'NIN',
              'idNumber': '****4321',
              'status': 'Rejected',
              'rejectionReason': 'Phone unreachable',
              'createdAtUtc': '2026-12-01T10:00:00Z',
              'decidedAtUtc': '2026-12-02T10:00:00Z',
            },
          ],
          'guarantorsRequired': 2,
          'canRiderGoOnline': false,
        });
      });

      final repo = ComplianceRepositoryImpl(ComplianceRemoteDatasource(dio));
      final status = await repo.getMyStatus();

      expect(status.level, DueDiligenceLevel.basic);
      expect(status.nextOfKin?.fullName, 'Chinedu Okafor');
      expect(status.guarantors, hasLength(1));
      expect(status.guarantors.first.status, GuarantorStatus.rejected);
      expect(status.guarantors.first.rejectionReason, 'Phone unreachable');
      expect(status.canRiderGoOnline, isFalse);
    });

    test('saveNextOfKin maps 400 validation error to phoneNumber field',
        () async {
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        expect(options.path, ApiPaths.complianceNextOfKin);
        expect(options.method, 'PUT');
        return _json(400, {
          'error':
              'phoneNumber must include the country code, for example +2348012345678.',
        });
      });

      final repo = ComplianceRepositoryImpl(ComplianceRemoteDatasource(dio));

      await expectLater(
        () => repo.saveNextOfKin(
          const NextOfKin(
            fullName: 'Chinedu Okafor',
            relationship: 'Brother',
            phoneNumber: '08012345678',
            address: '14 Admiralty Way',
          ),
        ),
        throwsA(
          isA<ValidationFailure>().having(
            (f) => f.fieldErrors['phoneNumber'],
            'phoneNumber error',
            contains('country code'),
          ),
        ),
      );
    });

    test('add, update, and delete guarantor hit the documented endpoints',
        () async {
      final calls = <String>[];
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost'));
      dio.httpClientAdapter = _FakeAdapter((options) async {
        calls.add('${options.method} ${options.path}');
        if (options.method == 'DELETE') {
          return ResponseBody.fromString('', 204);
        }
        return _json(options.method == 'POST' ? 201 : 200, {
          'id': 'g-2',
          'fullName': 'Ada Obi',
          'phoneNumber': '+2348022222222',
          'address': '10 Marina',
          'occupation': 'Accountant',
          'relationship': 'Aunt',
          'idType': 'Passport',
          'idNumber': '****9999',
          'status': 'Pending',
          'createdAtUtc': '2026-12-03T10:00:00Z',
        });
      });

      final repo = ComplianceRepositoryImpl(ComplianceRemoteDatasource(dio));
      const input = GuarantorInput(
        fullName: 'Ada Obi',
        phoneNumber: '+2348022222222',
        address: '10 Marina',
        occupation: 'Accountant',
        relationship: 'Aunt',
        idType: GuarantorIdType.passport,
        idNumber: 'A12349999',
      );

      final added = await repo.addGuarantor(input);
      expect(added.id, 'g-2');
      await repo.updateGuarantor('g-2', input);
      await repo.deleteGuarantor('g-2');

      expect(calls, [
        'POST /api/compliance/me/guarantors',
        'PUT /api/compliance/me/guarantors/g-2',
        'DELETE /api/compliance/me/guarantors/g-2',
      ]);
    });
  });
}
