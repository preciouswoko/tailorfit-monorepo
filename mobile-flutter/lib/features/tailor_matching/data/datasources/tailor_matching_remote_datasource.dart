import 'package:dio/dio.dart';

class TailorMatchingRemoteDatasource {
  final Dio _dio;

  TailorMatchingRemoteDatasource(this._dio);

  Future<Map<String, dynamic>> findMatches({
    required double latitude,
    required double longitude,
    String? category,
    String? priceBand,
    String? neededBy,
    int page = 1,
    int pageSize = 20,
  }) async {
    final queryParameters = <String, dynamic>{
      'latitude': latitude,
      'longitude': longitude,
      'page': page,
      'pageSize': pageSize,
      if (category != null && category.isNotEmpty) 'category': category,
      if (priceBand != null && priceBand.isNotEmpty) 'priceBand': priceBand,
      if (neededBy != null && neededBy.isNotEmpty) 'neededBy': neededBy,
    };

    final response = await _dio.get<Map<String, dynamic>>(
      '/api/tailors/matches',
      queryParameters: queryParameters,
    );
    return response.data ?? const <String, dynamic>{};
  }
}
