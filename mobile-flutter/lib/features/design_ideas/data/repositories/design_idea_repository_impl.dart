import 'dart:typed_data';

import '../../domain/entities/design_idea_entities.dart';
import '../../domain/repositories/design_idea_repository.dart';
import '../datasources/design_idea_remote_datasource.dart';

class DesignIdeaRepositoryImpl implements DesignIdeaRepository {
  final DesignIdeaRemoteDatasource _remote;

  DesignIdeaRepositoryImpl(this._remote);

  @override
  Future<DesignIdeaStart> start({required String contentType}) =>
      _remote.start(contentType: contentType);

  @override
  Future<void> uploadFabricPhoto({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) =>
      _remote.uploadFabricPhoto(
        uploadUrl: uploadUrl,
        bytes: bytes,
        contentType: contentType,
      );

  @override
  Future<DesignIdea> submit({
    required String ideaId,
    required String category,
    required Map<String, String> answers,
  }) =>
      _remote.submit(ideaId: ideaId, category: category, answers: answers);

  @override
  Future<DesignIdea> get(String ideaId) => _remote.get(ideaId);

  @override
  Future<DesignIdea> choose({
    required String ideaId,
    required String optionId,
  }) =>
      _remote.choose(ideaId: ideaId, optionId: optionId);
}
