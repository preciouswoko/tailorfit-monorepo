import 'package:dio/dio.dart';
import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/catalogue_entities.dart';
import '../models/catalogue_models.dart';

class CatalogueRemoteDatasource {
  final Dio _dio;

  CatalogueRemoteDatasource(this._dio);

  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final params = <String, dynamic>{
        'page': page,
        'pageSize': pageSize,
      };
      if (category != null) params['category'] = category.apiValue;
      final trimmedCity = city?.trim();
      if (trimmedCity != null && trimmedCity.isNotEmpty) {
        params['city'] = trimmedCity;
      }
      final trimmedCc = countryCode?.trim().toUpperCase();
      if (trimmedCc != null && trimmedCc.length == 2) {
        params['countryCode'] = trimmedCc;
      }
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.designsBestSellers,
        queryParameters: params,
      );
      return CatalogueModels.designSummaryPageFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.designs,
        queryParameters: filter.toQueryParameters(
          page: page,
          pageSize: pageSize,
        ),
      );
      return CatalogueModels.designSummaryPageFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<DesignDetail> getDesignDetail(String designId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.design(designId),
      );
      return CatalogueModels.designDetailFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.tailors,
        queryParameters: filter.toQueryParameters(
          page: page,
          pageSize: pageSize,
        ),
      );
      return CatalogueModels.tailorSummaryPageFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorPublicProfile> getTailorProfile(String tailorId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.tailor(tailorId),
      );
      return CatalogueModels.tailorPublicProfileFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.tailorDesigns(tailorId),
        queryParameters: {'page': page, 'pageSize': pageSize},
      );
      return CatalogueModels.designSummaryPageFromJson(response.data!);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
