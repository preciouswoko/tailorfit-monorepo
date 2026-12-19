import 'dart:typed_data';

import '../entities/design_idea_entities.dart';

abstract interface class DesignIdeaRepository {
  /// Creates an idea and returns where to upload the fabric photo.
  Future<DesignIdeaStart> start({required String contentType});

  Future<void> uploadFabricPhoto({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  });

  Future<DesignIdea> submit({
    required String ideaId,
    required String category,
    required Map<String, String> answers,
  });

  Future<DesignIdea> get(String ideaId);

  Future<DesignIdea> choose({required String ideaId, required String optionId});
}
