import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/custom_requests/domain/entities/custom_request_entities.dart';
import 'package:tailorfit_mobile/features/design_ideas/domain/entities/design_idea_entities.dart';
import 'package:tailorfit_mobile/features/design_ideas/domain/repositories/design_idea_repository.dart';
import 'package:tailorfit_mobile/features/design_ideas/presentation/state/design_ideas_controller.dart';

Map<String, dynamic> _questionnaire() => {
      'garments': [
        {'value': 'Gown', 'label': 'Gown'},
        {'value': 'Agbada', 'label': 'Agbada'},
      ],
      'questions': [
        {
          'id': 'occasion',
          'prompt': 'What is the occasion?',
          'options': [
            {'value': 'Wedding', 'label': 'Wedding'},
          ],
        },
      ],
      'maxQuestions': 5,
    };

Map<String, dynamic> _spec({bool concept = true}) => {
      'ideaId': 'idea-1',
      'source': concept ? 'Concept' : 'Catalogue',
      'isConcept': concept,
      'title': concept ? 'Gown concept' : 'Emerald gown',
      'category': 'Gown',
      'answers': [
        {
          'questionId': 'occasion',
          'question': 'What is the occasion?',
          'value': 'Wedding',
          'answer': 'Wedding',
        },
      ],
      'fabricColours': ['#4A1424', '#D9BC82'],
      'fabricPattern': 'Patterned',
      'fabricPhotoUrl': 'https://r2.example/fabric.jpg',
      'imageUrl': 'https://r2.example/concept-0.jpg',
      'catalogueDesignId': concept ? null : 'design-9',
      'chosenAtUtc': '2026-12-18T10:00:00Z',
    };

Map<String, dynamic> _idea({
  String conceptStatus = 'Completed',
  bool withConcept = true,
  Map<String, dynamic>? spec,
}) =>
    {
      'ideaId': 'idea-1',
      'status': spec == null ? 'Ready' : 'Chosen',
      'category': 'Gown',
      'answers': const [],
      'fabric': {
        'colours': ['#4A1424'],
        'pattern': 'Solid',
      },
      'conceptStatus': conceptStatus,
      'conceptsRequested': 4,
      'options': [
        {
          'optionId': 'opt-cat',
          'kind': 'Catalogue',
          'isConcept': false,
          'title': 'Emerald gown',
          'designId': 'design-9',
          'tailorBusinessName': 'Ada Couture',
          'priceMinor': 4500000,
        },
        if (withConcept)
          {
            'optionId': 'opt-con',
            'kind': 'Concept',
            'isConcept': true,
            'title': 'Gown concept',
            'imageUrl': 'https://r2.example/concept-0.jpg',
          },
      ],
      'chosenOptionId': spec == null ? null : 'opt-con',
      'spec': spec,
    };

class _FakeRepo implements DesignIdeaRepository {
  final List<String> calls = [];
  AppFailure? submitFailure;
  Object? startFailure;
  int uploadFailures = 0;
  Object? chooseFailure;
  final List<DesignIdea> gets = [];
  Map<String, String>? submittedAnswers;

  @override
  Future<DesignIdeaStart> start({required String contentType}) async {
    calls.add('start:$contentType');
    if (startFailure != null) throw startFailure!;
    return DesignIdeaStart.fromJson({
      'ideaId': 'idea-1',
      'uploadUrl': 'https://r2.example/upload',
      'questionnaire': _questionnaire(),
    });
  }

  @override
  Future<void> uploadFabricPhoto({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    calls.add('upload:$uploadUrl');
    if (uploadFailures > 0) {
      uploadFailures--;
      throw const NetworkFailure('No internet connection.');
    }
  }

  @override
  Future<DesignIdea> submit({
    required String ideaId,
    required String category,
    required Map<String, String> answers,
  }) async {
    calls.add('submit:$category');
    submittedAnswers = answers;
    if (submitFailure != null) throw submitFailure!;
    return DesignIdea.fromJson(
        _idea(conceptStatus: 'Pending', withConcept: false));
  }

  @override
  Future<DesignIdea> get(String ideaId) async {
    calls.add('get');
    return gets.isNotEmpty ? gets.removeAt(0) : DesignIdea.fromJson(_idea());
  }

  @override
  Future<DesignIdea> choose({
    required String ideaId,
    required String optionId,
  }) async {
    calls.add('choose:$optionId');
    if (chooseFailure != null) throw chooseFailure!;
    return DesignIdea.fromJson(_idea(spec: _spec()));
  }
}

void main() {
  group('design idea entities', () {
    test('parse options with catalogue first and concepts labelled', () {
      final idea = DesignIdea.fromJson(_idea());
      expect(idea.catalogueOptions.single.designId, 'design-9');
      expect(idea.catalogueOptions.single.tailorBusinessName, 'Ada Couture');
      expect(idea.conceptOptions.single.isConcept, isTrue);
      expect(idea.fabric!.colours, ['#4A1424']);
      expect(idea.isDrawingConcepts, isFalse);
      expect(
          DesignIdea.fromJson(_idea(conceptStatus: 'Pending'))
              .isDrawingConcepts,
          isTrue);
    });

    test('spec parses and builds a custom request draft', () {
      final idea = DesignIdea.fromJson(_idea(spec: _spec()));
      final spec = idea.spec!;
      expect(spec.isConcept, isTrue);
      expect(spec.fabricColours, hasLength(2));
      expect(DesignSpec.tryParse(null), isNull);

      final draft = DesignIdeaRequestDraft.fromIdea(idea, spec);
      expect(draft.ideaId, 'idea-1');
      expect(draft.category, 'Gown');
      expect(draft.imageUrl, 'https://r2.example/concept-0.jpg');
      expect(draft.description, contains('wedding'));
    });

    test('custom request detail carries the design spec', () {
      final detail = CustomRequestDetail.fromJson({
        'requestId': 'r1',
        'title': 'Gown',
        'status': 'Open',
        'designSpec': _spec(),
      });
      expect(detail.designSpec!.title, 'Gown concept');
      expect(
        CustomRequestDetail.fromJson({'requestId': 'r2'}).designSpec,
        isNull,
      );
    });
  });

  group('requests send the design idea id', () {
    const address = OrderAddress(
      line: '1 Allen Avenue',
      city: 'Lagos',
      countryCode: 'NG',
      phoneNumber: '+2348000000000',
    );

    test('place order sends designIdeaId only with a design', () {
      const withDesign = PlaceOrderRequest(
        designId: 'design-9',
        measurementVersionId: 'm1',
        deliveryAddress: address,
        acceptCancellationTerms: true,
        designIdeaId: 'idea-1',
      );
      expect(withDesign.toJson()['designIdeaId'], 'idea-1');

      const withQuote = PlaceOrderRequest(
        customQuoteId: 'q1',
        measurementVersionId: 'm1',
        deliveryAddress: address,
        acceptCancellationTerms: true,
        designIdeaId: 'idea-1',
      );
      expect(withQuote.toJson().containsKey('designIdeaId'), isFalse);
    });

    test('custom request input sends designIdeaId when set', () {
      const input = CreateCustomRequestInput(
        title: 'Gown concept from my fabric',
        description: 'Please make it from my fabric.',
        hasMaterial: true,
        latitude: 6.5,
        longitude: 3.3,
        city: 'Lagos',
        countryCode: 'ng',
        designIdeaId: 'idea-1',
      );
      expect(input.toJson()['designIdeaId'], 'idea-1');
      expect(
        const CreateCustomRequestInput(
          title: 'Gown',
          description: 'A plain gown please.',
          hasMaterial: true,
          latitude: 6.5,
          longitude: 3.3,
          city: 'Lagos',
          countryCode: 'NG',
        ).toJson().containsKey('designIdeaId'),
        isFalse,
      );
    });
  });

  group('DesignIdeasController', () {
    test('photo, questions, options and polling until concepts finish',
        () async {
      final repo = _FakeRepo();
      final controller = DesignIdeasController(
        repo,
        pollInterval: const Duration(milliseconds: 10),
      );
      addTearDown(controller.dispose);

      await controller.usePhoto(Uint8List.fromList([1, 2, 3]), 'image/jpeg');
      expect(controller.state.step, DesignIdeaStep.questions);
      expect(controller.state.photoUploaded, isTrue);
      expect(controller.state.questionnaire!.garments, hasLength(2));
      expect(controller.state.canSubmit, isFalse);

      controller.selectGarment('Gown');
      controller.toggleAnswer('occasion', 'Wedding');
      controller.toggleAnswer('fit', 'Fitted');
      controller.toggleAnswer('fit', 'Fitted');
      expect(controller.state.answers, {'occasion': 'Wedding'});

      await controller.submit();
      expect(repo.submittedAnswers, {'occasion': 'Wedding'});
      expect(controller.state.step, DesignIdeaStep.options);
      expect(controller.state.idea!.isDrawingConcepts, isTrue);

      await Future<void>.delayed(const Duration(milliseconds: 60));
      expect(controller.state.idea!.isDrawingConcepts, isFalse);
      expect(controller.state.idea!.conceptOptions, hasLength(1));
      final polls = repo.calls.where((c) => c == 'get').length;
      await Future<void>.delayed(const Duration(milliseconds: 40));
      expect(repo.calls.where((c) => c == 'get').length, polls);

      final chosen = await controller.choose('opt-con');
      expect(chosen!.spec!.isConcept, isTrue);
      expect(controller.state.idea!.chosenOptionId, 'opt-con');
    });

    test('a failed submit keeps the questions and shows the error', () async {
      final repo = _FakeRepo()
        ..submitFailure =
            const ValidationFailure('Pick what you would like made.');
      final controller = DesignIdeasController(repo);
      addTearDown(controller.dispose);

      await controller.usePhoto(Uint8List.fromList([1]), 'image/png');
      controller.selectGarment('Gown');
      await controller.submit();

      expect(controller.state.step, DesignIdeaStep.questions);
      expect(controller.state.error, 'Pick what you would like made.');
      expect(controller.state.isSubmitting, isFalse);
    });

    test('a failed start goes back to the photo step with the error', () async {
      final repo = _FakeRepo()
        ..startFailure = const ServerFailure('Storage is unavailable.');
      final controller = DesignIdeasController(repo);
      addTearDown(controller.dispose);

      await controller.usePhoto(Uint8List.fromList([1]), 'image/jpeg');

      expect(controller.state.step, DesignIdeaStep.photo);
      expect(controller.state.error, 'Storage is unavailable.');
      expect(controller.state.isUploading, isFalse);
    });

    test('a failed upload can be retried, keeping the answers', () async {
      final repo = _FakeRepo()..uploadFailures = 1;
      final controller = DesignIdeasController(repo);
      addTearDown(controller.dispose);

      await controller.usePhoto(Uint8List.fromList([1]), 'image/webp');
      expect(controller.state.error, 'No internet connection.');
      controller.selectGarment('Gown');
      expect(controller.state.uploadFailed, isTrue);
      expect(controller.state.canSubmit, isFalse);

      await controller.retryUpload();
      expect(controller.state.photoUploaded, isTrue);
      expect(controller.state.uploadFailed, isFalse);
      expect(controller.state.error, isNull);
      expect(controller.state.garment, 'Gown');
      expect(controller.state.canSubmit, isTrue);
      expect(repo.calls.where((c) => c == 'start:image/webp'), hasLength(2));

      controller.startOver();
      expect(controller.state.step, DesignIdeaStep.photo);
      expect(controller.state.photoBytes, isNull);
    });

    test('an unexpected error while choosing clears the spinner', () async {
      final repo = _FakeRepo()..chooseFailure = StateError('boom');
      final controller = DesignIdeasController(repo);
      addTearDown(controller.dispose);

      await controller.usePhoto(Uint8List.fromList([1]), 'image/jpeg');
      expect(await controller.choose('opt-cat'), isNull);
      expect(controller.state.choosingOptionId, isNull);
      expect(controller.state.error, isNotNull);
    });
  });
}
