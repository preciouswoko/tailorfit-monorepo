import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../../core/utils/validators.dart';
import '../../domain/entities/due_diligence.dart';
import '../models/compliance_models.dart';

class ComplianceRemoteDatasource {
  final Dio _dio;

  const ComplianceRemoteDatasource(this._dio);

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

  Map<String, dynamic> _normalizedGuarantorPayload(GuarantorInput input) {
    return {
      ...input.toJson(),
      'phoneNumber': Validators.normalizePhone(input.phoneNumber),
    };
  }
}
