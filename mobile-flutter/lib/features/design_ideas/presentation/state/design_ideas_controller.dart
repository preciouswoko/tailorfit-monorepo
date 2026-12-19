import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/design_idea_remote_datasource.dart';
import '../../data/repositories/design_idea_repository_impl.dart';
import '../../domain/entities/design_idea_entities.dart';
import '../../domain/repositories/design_idea_repository.dart';

final designIdeaRepositoryProvider = Provider<DesignIdeaRepository>((ref) {
  return DesignIdeaRepositoryImpl(
    DesignIdeaRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

/// Photo first, then the garment and questions, then the design options.
enum DesignIdeaStep { photo, questions, options }

class DesignIdeasState {
  final DesignIdeaStep step;
  final Uint8List? photoBytes;
  final String? photoContentType;
  final String? ideaId;
  final DesignQuestionnaire? questionnaire;
  final bool isUploading;
  final bool photoUploaded;
  final String? garment;
  final Map<String, String> answers;
  final bool isSubmitting;
  final DesignIdea? idea;
  final String? choosingOptionId;
  final String? error;

  const DesignIdeasState({
    this.step = DesignIdeaStep.photo,
    this.photoBytes,
    this.photoContentType,
    this.ideaId,
    this.questionnaire,
    this.isUploading = false,
    this.photoUploaded = false,
    this.garment,
    this.answers = const {},
    this.isSubmitting = false,
    this.idea,
    this.choosingOptionId,
    this.error,
  });

  /// The photo is not uploading and didn't upload: offer a retry or retake.
  bool get uploadFailed => !isUploading && !photoUploaded && photoBytes != null;

  bool get canSubmit =>
      photoUploaded && garment != null && !isSubmitting && !isUploading;

  DesignIdeasState copyWith({
    DesignIdeaStep? step,
    Uint8List? photoBytes,
    String? ideaId,
    DesignQuestionnaire? questionnaire,
    bool? isUploading,
    bool? photoUploaded,
    String? garment,
    Map<String, String>? answers,
    bool? isSubmitting,
    DesignIdea? idea,
    String? choosingOptionId,
    bool clearChoosing = false,
    String? error,
    bool clearError = false,
  }) =>
      DesignIdeasState(
        step: step ?? this.step,
        photoBytes: photoBytes ?? this.photoBytes,
        photoContentType: photoContentType,
        ideaId: ideaId ?? this.ideaId,
        questionnaire: questionnaire ?? this.questionnaire,
        isUploading: isUploading ?? this.isUploading,
        photoUploaded: photoUploaded ?? this.photoUploaded,
        garment: garment ?? this.garment,
        answers: answers ?? this.answers,
        isSubmitting: isSubmitting ?? this.isSubmitting,
        idea: idea ?? this.idea,
        choosingOptionId:
            clearChoosing ? null : (choosingOptionId ?? this.choosingOptionId),
        error: clearError ? null : (error ?? this.error),
      );
}

/// Runs the fabric photo to design ideas flow (T38). The photo uploads while
/// the customer answers; catalogue options show at once and concept images
/// are polled for while the worker draws them.
class DesignIdeasController extends StateNotifier<DesignIdeasState> {
  final DesignIdeaRepository _repo;
  final Duration _pollInterval;
  Timer? _pollTimer;

  DesignIdeasController(
    this._repo, {
    Duration pollInterval = const Duration(seconds: 4),
  })  : _pollInterval = pollInterval,
        super(const DesignIdeasState());

  static const _uploadError =
      'Could not upload your fabric photo. Please try again.';
  static const _genericError = 'Something went wrong. Please try again.';

  /// Starts the idea and uploads the fabric photo in the background. If the
  /// idea can't be started the customer goes back to the photo step with the
  /// error; if only the upload fails they stay on the questions and can retry.
  Future<void> usePhoto(Uint8List bytes, String contentType) async {
    state = DesignIdeasState(
      step: DesignIdeaStep.questions,
      photoBytes: bytes,
      photoContentType: contentType,
      isUploading: true,
      garment: state.garment,
      answers: state.answers,
    );
    final DesignIdeaStart started;
    try {
      started = await _repo.start(contentType: contentType);
    } catch (e) {
      if (!mounted) return;
      state =
          DesignIdeasState(error: e is AppFailure ? e.message : _uploadError);
      return;
    }
    if (!mounted) return;
    state = state.copyWith(
      ideaId: started.ideaId,
      questionnaire: started.questionnaire,
    );
    try {
      await _repo.uploadFabricPhoto(
        uploadUrl: started.uploadUrl,
        bytes: bytes,
        contentType: contentType,
      );
      if (!mounted) return;
      state = state.copyWith(
        isUploading: false,
        photoUploaded: true,
        clearError: true,
      );
    } catch (e) {
      if (!mounted) return;
      state = state.copyWith(
        isUploading: false,
        error: e is AppFailure ? e.message : _uploadError,
      );
    }
  }

  /// Uploads the same photo again, keeping the garment and answers.
  Future<void> retryUpload() async {
    final bytes = state.photoBytes;
    final contentType = state.photoContentType;
    if (bytes == null || contentType == null || state.isUploading) return;
    await usePhoto(bytes, contentType);
  }

  /// Back to the photo step to take or choose another photo.
  void startOver() {
    _pollTimer?.cancel();
    state = const DesignIdeasState();
  }

  void selectGarment(String value) =>
      state = state.copyWith(garment: value, clearError: true);

  /// Sets an answer, or clears it when the same option is tapped again.
  void toggleAnswer(String questionId, String value) {
    final answers = Map<String, String>.from(state.answers);
    if (answers[questionId] == value) {
      answers.remove(questionId);
    } else {
      answers[questionId] = value;
    }
    state = state.copyWith(answers: answers);
  }

  Future<void> submit() async {
    final ideaId = state.ideaId;
    final garment = state.garment;
    if (!state.canSubmit || ideaId == null || garment == null) return;
    state = state.copyWith(isSubmitting: true, clearError: true);
    try {
      final idea = await _repo.submit(
        ideaId: ideaId,
        category: garment,
        answers: state.answers,
      );
      if (!mounted) return;
      state = state.copyWith(
        isSubmitting: false,
        idea: idea,
        step: DesignIdeaStep.options,
      );
      _pollWhileDrawing(idea);
    } catch (e) {
      if (!mounted) return;
      state = state.copyWith(
        isSubmitting: false,
        error: e is AppFailure ? e.message : _genericError,
      );
    }
  }

  /// Saves the choice and returns the idea with its spec, or null on failure.
  Future<DesignIdea?> choose(String optionId) async {
    final ideaId = state.ideaId;
    if (ideaId == null || state.choosingOptionId != null) return null;
    state = state.copyWith(choosingOptionId: optionId, clearError: true);
    try {
      final idea = await _repo.choose(ideaId: ideaId, optionId: optionId);
      if (!mounted) return null;
      state = state.copyWith(idea: idea, clearChoosing: true);
      return idea;
    } catch (e) {
      if (!mounted) return null;
      state = state.copyWith(
        clearChoosing: true,
        error: e is AppFailure ? e.message : _genericError,
      );
      return null;
    }
  }

  void _pollWhileDrawing(DesignIdea idea) {
    _pollTimer?.cancel();
    if (!idea.isDrawingConcepts) return;
    _pollTimer = Timer.periodic(_pollInterval, (_) => _refresh());
  }

  Future<void> _refresh() async {
    final ideaId = state.ideaId;
    if (ideaId == null) return;
    try {
      final idea = await _repo.get(ideaId);
      if (!mounted) return;
      state = state.copyWith(idea: idea);
      if (!idea.isDrawingConcepts) _pollTimer?.cancel();
    } catch (_) {
      // A missed poll is retried on the next tick.
    }
  }

  @override
  void dispose() {
    _pollTimer?.cancel();
    super.dispose();
  }
}

final designIdeasControllerProvider =
    StateNotifierProvider.autoDispose<DesignIdeasController, DesignIdeasState>(
        (ref) {
  return DesignIdeasController(ref.watch(designIdeaRepositoryProvider));
});
