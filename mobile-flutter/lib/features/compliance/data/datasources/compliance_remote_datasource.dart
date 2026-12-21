import 'dart:typed_data';

import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../../core/utils/validators.dart';
import '../../domain/entities/customer_kyc.dart';
import '../../domain/entities/due_diligence.dart';
import '../models/compliance_models.dart';
import '../models/customer_kyc_models.dart';

class ComplianceRemoteDatasource {
  static const Set<String> allowedKycContentTypes = {
    'image/jpeg',
    'image/png',
    'image/webp',
    'application/pdf',
  };

  final Dio _dio;
  final Dio _uploadDio;

  ComplianceRemoteDatasource(
    this._dio, {
    Dio? uploadDio,
  }) : _uploadDio = uploadDio ??
            Dio(
              BaseOptions(
                connectTimeout: const Duration(seconds: 20),
                sendTimeout: const Duration(seconds: 45),
                receiveTimeout: const Duration(seconds: 20),
              ),
            );

  Future<DueDiligenceStatus> getMyStatus() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.complianceMe);
      return ComplianceModels.statusFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<DueDiligenceStatus> saveNextOfKin(NextOfKin nextOfKin) async {
    try {
      final payload = {
        'fullName': nextOfKin.fullName.trim(),
        'relationship': nextOfKin.relationship.trim(),
        'phoneNumber': Validators.normalizePhone(nextOfKin.phoneNumber),
        'address': nextOfKin.address.trim(),
      };
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.complianceNextOfKin,
        data: payload,
      );
      return ComplianceModels.statusFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<Guarantor> addGuarantor(GuarantorInput input) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.complianceGuarantors,
        data: _normalizedGuarantorPayload(input),
      );
      return ComplianceModels.guarantorFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<Guarantor> updateGuarantor(
    String guarantorId,
    GuarantorInput input,
  ) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.complianceGuarantor(guarantorId),
        data: _normalizedGuarantorPayload(input),
      );
      return ComplianceModels.guarantorFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> deleteGuarantor(String guarantorId) async {
    try {
      await _dio.delete<void>(ApiPaths.complianceGuarantor(guarantorId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomerKyc?> getMyKyc() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.complianceMyKyc);
      return CustomerKycModels.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 404) return null;
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomerKyc> saveMyKyc({
    required CustomerIdType idType,
    required String idNumber,
  }) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.complianceMyKyc,
        data: {
          'idType': idType.apiValue,
          'idNumber': idNumber.trim(),
        },
      );
      return CustomerKycModels.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomerKycUploadTicket> requestMyKycDocumentUpload({
    required CustomerKycDocumentType type,
    required String contentType,
  }) async {
    final normalizedType = contentType.trim().toLowerCase();
    if (!allowedKycContentTypes.contains(normalizedType)) {
      throw const ValidationFailure(
        'Please upload a JPEG, PNG, WebP image or PDF document.',
      );
    }
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.complianceMyKycDocuments,
        data: {
          'type': type.apiValue,
          'contentType': normalizedType,
        },
      );
      return CustomerKycModels.uploadTicketFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> uploadBytesToPresignedUrl({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream<List<int>>.fromIterable([bytes]),
        options: Options(
          headers: {
            Headers.contentTypeHeader: contentType,
            Headers.contentLengthHeader: bytes.length,
          },
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
  }

  Future<void> deleteMyKycDocument(String documentId) async {
    try {
      await _dio.delete<void>(ApiPaths.complianceMyKycDocument(documentId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<CustomerKyc> submitMyKyc() async {
    try {
      final response =
          await _dio.post<Map<String, dynamic>>(ApiPaths.complianceMyKycSubmit);
      return CustomerKycModels.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Map<String, dynamic> _normalizedGuarantorPayload(GuarantorInput input) {
    return {
      ...input.toJson(),
      'phoneNumber': Validators.normalizePhone(input.phoneNumber),
    };
  }
}
