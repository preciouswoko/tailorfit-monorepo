import 'dart:typed_data';

import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/measurement_entities.dart';
import '../models/measurement_models.dart';
import '../../../../shared/entities/gender.dart';

class MeasurementRemoteDatasource {
  final Dio _apiDio;
  final Dio _uploadDio;

  MeasurementRemoteDatasource(
    this._apiDio, {
    Dio? uploadDio,
  }) : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 45),
                sendTimeout: const Duration(seconds: 90),
                receiveTimeout: const Duration(seconds: 60),
              ),
            );

  Future<List<MeasurementSetSummary>> getSets() async {
    try {
      final response = await _apiDio.get<dynamic>(ApiPaths.measurementSets);
      final raw = response.data is List ? response.data as List : const [];
      return raw
          .whereType<Map<String, dynamic>>()
          .map(MeasurementModels.parseSetSummary)
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementSet> getSet(String setId) async {
    try {
      final response = await _apiDio.get<Map<String, dynamic>>(
        ApiPaths.measurementSet(setId),
      );
      return MeasurementModels.parseSet(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) async {
    try {
      final body = <String, dynamic>{
        'values': values.toJson(),
        'relationship': relationship.apiValue,
        if (gender != null) 'gender': gender.apiValue,
      };
      if (name != null && name.trim().isNotEmpty) {
        body['name'] = name.trim();
      }
      if (notes != null && notes.trim().isNotEmpty) {
        body['notes'] = notes.trim();
      }

      final response = await _apiDio.post<Map<String, dynamic>>(
        ApiPaths.measurementSets,
        data: body,
      );
      return MeasurementModels.parseSet(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) async {
    try {
      final body = <String, dynamic>{
        if (name != null && name.trim().isNotEmpty) 'name': name.trim(),
        if (relationship != null) 'relationship': relationship.apiValue,
        if (gender != null) 'gender': gender.apiValue,
      };
      final response = await _apiDio.patch<Map<String, dynamic>>(
        ApiPaths.measurementSet(setId),
        data: body,
      );
      return MeasurementModels.parseSet(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  }) async {
    try {
      final body = <String, dynamic>{
        'values': values.toJson(),
      };
      if (notes != null && notes.trim().isNotEmpty) {
        body['notes'] = notes.trim();
      }

      final response = await _apiDio.post<Map<String, dynamic>>(
        ApiPaths.measurementSetVersions(setId),
        data: body,
      );
      return MeasurementModels.parseVersion(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementVersion> getVersion({
    required String setId,
    required int number,
  }) async {
    try {
      final response = await _apiDio.get<Map<String, dynamic>>(
        ApiPaths.measurementSetVersion(setId, number),
      );
      return MeasurementModels.parseVersion(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<List<UserConsent>> getActiveConsents() async {
    try {
      final response = await _apiDio.get<Map<String, dynamic>>(ApiPaths.userMe);
      return MeasurementModels.parseConsentsFromProfile(
        response.data ?? const {},
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<UserConsent> grantBodyScanConsent() async {
    try {
      final response = await _apiDio.post<Map<String, dynamic>>(
        ApiPaths.userConsents,
        data: const {
          'purpose': ConsentPolicies.bodyScanProcessing,
          'policyVersion': ConsentPolicies.bodyScanPolicyVersion,
        },
      );
      return MeasurementModels.parseConsent(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> withdrawBodyScanConsent() async {
    try {
      await _apiDio.delete<void>(
        ApiPaths.userConsent(ConsentPolicies.bodyScanProcessing),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) async {
    try {
      final body = <String, dynamic>{
        'heightCm': MeasurementUnit.roundOneDecimal(heightCm),
      };
      if (weightKg != null) {
        body['weightKg'] = MeasurementUnit.roundOneDecimal(weightKg);
      }
      final trimmedSetId = targetSetId?.trim();
      if (trimmedSetId != null && trimmedSetId.isNotEmpty) {
        body['targetSetId'] = trimmedSetId;
      }
      final trimmedName = targetName?.trim();
      if (trimmedName != null && trimmedName.isNotEmpty) {
        body['targetName'] = trimmedName;
      }
      if (targetRelationship != null) {
        body['targetRelationship'] = targetRelationship.apiValue;
      }
      if (targetGender != null) {
        body['targetGender'] = targetGender.apiValue;
      }

      final response = await _apiDio.post<Map<String, dynamic>>(
        ApiPaths.scans,
        data: body,
      );
      return MeasurementModels.parseCreateScan(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  /// Uploads raw JPEG bytes to a pre-signed R2 URL without TailorFit auth headers.
  Future<void> uploadPresignedPhoto({
    required String uploadUrl,
    required Uint8List bytes,
  }) async {
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream<List<int>>.fromIterable([bytes]),
        options: Options(
          headers: {
            Headers.contentTypeHeader: 'image/jpeg',
            Headers.contentLengthHeader: bytes.length,
          },
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
  }

  Future<void> dispatchScan(String scanId) async {
    try {
      await _apiDio.post<dynamic>(ApiPaths.scanDispatch(scanId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<ScanResult> getScan(String scanId) async {
    try {
      final response = await _apiDio.get<Map<String, dynamic>>(
        ApiPaths.scan(scanId),
      );
      return MeasurementModels.parseScanResult(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<List<ScanResult>> getMyScans() async {
    try {
      final response = await _apiDio.get<dynamic>(ApiPaths.scansMe);
      final raw = response.data is List ? response.data as List : const [];
      return raw
          .whereType<Map<String, dynamic>>()
          .map(MeasurementModels.parseScanResult)
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementReminder> getReminder() async {
    try {
      final response = await _apiDio.get<Map<String, dynamic>>(
        ApiPaths.measurementReminder,
      );
      return MeasurementModels.parseReminder(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MeasurementReminder> setReminderEnabled(bool enabled) async {
    try {
      final response = await _apiDio.put<Map<String, dynamic>>(
        ApiPaths.measurementReminder,
        data: {'enabled': enabled},
      );
      return MeasurementModels.parseReminder(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<ScanDataDeleted> deleteMyScanData() async {
    try {
      final response = await _apiDio.delete<Map<String, dynamic>>(
        ApiPaths.scansMe,
      );
      return MeasurementModels.parseScanDataDeleted(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
