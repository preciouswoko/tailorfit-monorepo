import 'dart:typed_data';

import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/design_idea_entities.dart';

class DesignIdeaRemoteDatasource {
  final Dio _dio;
  final Dio _uploadDio;

  DesignIdeaRemoteDatasource(this._dio, {Dio? uploadDio})
      : _uploadDio = uploadDio ?? Dio();

  Future<DesignIdeaStart> start({required String contentType}) async {
    final data = await _post(
      ApiPaths.designIdeas,
      <String, dynamic>{'contentType': contentType},
    );
    return DesignIdeaStart.fromJson(data);
  }

  Future<void> uploadFabricPhoto({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    try {
      await _uploadDio.put<void>(
        uploadUrl,
        data: Stream.fromIterable(<List<int>>[bytes]),
        options: Options(
          headers: <String, dynamic>{
            Headers.contentTypeHeader: contentType,
            Headers.contentLengthHeader: bytes.length,
          },
        ),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.mapUpload(e);
    }
  }

  Future<DesignIdea> submit({
    required String ideaId,
    required String category,
    required Map<String, String> answers,
  }) async {
    final data = await _post(
      ApiPaths.designIdeaSubmit(ideaId),
      <String, dynamic>{'category': category, 'answers': answers},
    );
    return DesignIdea.fromJson(data);
  }

  Future<DesignIdea> get(String ideaId) async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.designIdea(ideaId));
      return DesignIdea.fromJson(response.data ?? const <String, dynamic>{});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<DesignIdea> choose({
    required String ideaId,
    required String optionId,
  }) async {
    final data = await _post(
      ApiPaths.designIdeaChoose(ideaId),
      <String, dynamic>{'optionId': optionId},
    );
    return DesignIdea.fromJson(data);
  }

  Future<Map<String, dynamic>> _post(
      String path, Map<String, dynamic> body) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(path, data: body);
      return response.data ?? const <String, dynamic>{};
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
