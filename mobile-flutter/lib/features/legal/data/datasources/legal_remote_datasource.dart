import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/legal_document.dart';
import '../models/legal_models.dart';

class LegalRemoteDatasource {
  final Dio _dio;

  const LegalRemoteDatasource(this._dio);

  Future<List<LegalDocument>> fetchCurrentDocuments({String? role}) async {
    try {
      final response = await _dio.get<List<dynamic>>(
        ApiPaths.legalDocumentsCurrent,
        queryParameters: role != null ? {'role': role} : null,
      );
      final raw = response.data ?? const [];
      return raw
          .map((e) => LegalModels.documentFromJson(e as Map<String, dynamic>))
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MyTermsStatus> fetchMyStatus() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(ApiPaths.legalMe);
      return LegalModels.statusFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<MyTermsStatus> acceptTerms(List<TermsReference> accepted) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.legalMeAccept,
        data: {'accepted': accepted.map((e) => e.toJson()).toList()},
      );
      return LegalModels.statusFromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
