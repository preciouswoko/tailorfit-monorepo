/// Fabric photo to design ideas (T38). Mirrors `contracts/openapi.yaml`
/// (DesignQuestionnaire, DesignIdea, DesignOption, DesignSpec).
library;

String _string(Object? value) => value?.toString() ?? '';

String? _optionalString(Object? value) {
  final text = value?.toString().trim();
  return (text == null || text.isEmpty) ? null : text;
}

List<Map<String, dynamic>> _maps(Object? value) => value is List
    ? value.whereType<Map>().map((m) => Map<String, dynamic>.from(m)).toList()
    : const [];

List<String> _strings(Object? value) =>
    value is List ? value.map((v) => v.toString()).toList() : const [];

class DesignQuestionOption {
  final String value;
  final String label;

  const DesignQuestionOption({required this.value, required this.label});

  factory DesignQuestionOption.fromJson(Map<String, dynamic> json) =>
      DesignQuestionOption(
        value: _string(json['value']),
        label: _string(json['label']),
      );
}

class DesignQuestion {
  final String id;
  final String prompt;
  final List<DesignQuestionOption> options;

  const DesignQuestion({
    required this.id,
    required this.prompt,
    required this.options,
  });

  factory DesignQuestion.fromJson(Map<String, dynamic> json) => DesignQuestion(
        id: _string(json['id']),
        prompt: _string(json['prompt']),
        options:
            _maps(json['options']).map(DesignQuestionOption.fromJson).toList(),
      );
}

class DesignQuestionnaire {
  final List<DesignQuestionOption> garments;
  final List<DesignQuestion> questions;
  final int maxQuestions;

  const DesignQuestionnaire({
    required this.garments,
    required this.questions,
    required this.maxQuestions,
  });

  factory DesignQuestionnaire.fromJson(Map<String, dynamic> json) =>
      DesignQuestionnaire(
        garments:
            _maps(json['garments']).map(DesignQuestionOption.fromJson).toList(),
        questions:
            _maps(json['questions']).map(DesignQuestion.fromJson).toList(),
        maxQuestions: (json['maxQuestions'] as num?)?.toInt() ?? 5,
      );
}

class DesignIdeaStart {
  final String ideaId;
  final String uploadUrl;
  final DesignQuestionnaire questionnaire;

  const DesignIdeaStart({
    required this.ideaId,
    required this.uploadUrl,
    required this.questionnaire,
  });

  factory DesignIdeaStart.fromJson(Map<String, dynamic> json) =>
      DesignIdeaStart(
        ideaId: _string(json['ideaId']),
        uploadUrl: _string(json['uploadUrl']),
        questionnaire: DesignQuestionnaire.fromJson(
          Map<String, dynamic>.from(json['questionnaire'] as Map? ?? const {}),
        ),
      );
}

class DesignAnswer {
  final String questionId;
  final String question;
  final String value;
  final String answer;

  const DesignAnswer({
    required this.questionId,
    required this.question,
    required this.value,
    required this.answer,
  });

  factory DesignAnswer.fromJson(Map<String, dynamic> json) => DesignAnswer(
        questionId: _string(json['questionId']),
        question: _string(json['question']),
        value: _string(json['value']),
        answer: _string(json['answer']),
      );
}

/// A catalogue design that can be ordered as it is, or an AI concept image
/// that a tailor quotes to make. Concepts must always be labelled as such.
class DesignOption {
  final String optionId;
  final bool isConcept;
  final String title;
  final String? imageUrl;
  final String? designId;
  final String? tailorBusinessName;
  final int? priceMinor;
  final int? turnaroundDays;

  const DesignOption({
    required this.optionId,
    required this.isConcept,
    required this.title,
    this.imageUrl,
    this.designId,
    this.tailorBusinessName,
    this.priceMinor,
    this.turnaroundDays,
  });

  factory DesignOption.fromJson(Map<String, dynamic> json) => DesignOption(
        optionId: _string(json['optionId']),
        isConcept: json['isConcept'] == true || json['kind'] == 'Concept',
        title: _string(json['title']),
        imageUrl: _optionalString(json['imageUrl']),
        designId: _optionalString(json['designId']),
        tailorBusinessName: _optionalString(json['tailorBusinessName']),
        priceMinor: (json['priceMinor'] as num?)?.toInt(),
        turnaroundDays: (json['turnaroundDays'] as num?)?.toInt(),
      );
}

class FabricAnalysis {
  final List<String> colours;
  final String? pattern;

  const FabricAnalysis({required this.colours, this.pattern});

  factory FabricAnalysis.fromJson(Map<String, dynamic> json) => FabricAnalysis(
        colours: _strings(json['colours']),
        pattern: _optionalString(json['pattern']),
      );
}

/// The chosen design as saved on an order or custom request.
class DesignSpec {
  final String ideaId;
  final bool isConcept;
  final String title;
  final String category;
  final List<DesignAnswer> answers;
  final List<String> fabricColours;
  final String? fabricPattern;
  final String? fabricPhotoUrl;
  final String? imageUrl;
  final String? catalogueDesignId;

  const DesignSpec({
    required this.ideaId,
    required this.isConcept,
    required this.title,
    required this.category,
    required this.answers,
    required this.fabricColours,
    this.fabricPattern,
    this.fabricPhotoUrl,
    this.imageUrl,
    this.catalogueDesignId,
  });

  static DesignSpec? tryParse(Object? json) =>
      json is Map ? DesignSpec.fromJson(Map<String, dynamic>.from(json)) : null;

  factory DesignSpec.fromJson(Map<String, dynamic> json) => DesignSpec(
        ideaId: _string(json['ideaId']),
        isConcept: json['isConcept'] == true || json['source'] == 'Concept',
        title: _string(json['title']),
        category: _string(json['category']),
        answers: _maps(json['answers']).map(DesignAnswer.fromJson).toList(),
        fabricColours: _strings(json['fabricColours']),
        fabricPattern: _optionalString(json['fabricPattern']),
        fabricPhotoUrl: _optionalString(json['fabricPhotoUrl']),
        imageUrl: _optionalString(json['imageUrl']),
        catalogueDesignId: _optionalString(json['catalogueDesignId']),
      );
}

enum ConceptStatus {
  notRequested,
  pending,
  completed,
  failed;

  static ConceptStatus parse(Object? value) => switch (value?.toString()) {
        'Pending' => ConceptStatus.pending,
        'Completed' => ConceptStatus.completed,
        'Failed' => ConceptStatus.failed,
        _ => ConceptStatus.notRequested,
      };
}

class DesignIdea {
  final String ideaId;
  final String status;
  final String? category;
  final String? fabricPhotoUrl;
  final List<DesignAnswer> answers;
  final FabricAnalysis? fabric;
  final ConceptStatus conceptStatus;
  final int conceptsRequested;
  final List<DesignOption> options;
  final String? chosenOptionId;
  final DesignSpec? spec;

  const DesignIdea({
    required this.ideaId,
    required this.status,
    this.category,
    this.fabricPhotoUrl,
    this.answers = const [],
    this.fabric,
    this.conceptStatus = ConceptStatus.notRequested,
    this.conceptsRequested = 0,
    this.options = const [],
    this.chosenOptionId,
    this.spec,
  });

  bool get isDrawingConcepts => conceptStatus == ConceptStatus.pending;

  List<DesignOption> get catalogueOptions =>
      options.where((o) => !o.isConcept).toList();

  List<DesignOption> get conceptOptions =>
      options.where((o) => o.isConcept).toList();

  factory DesignIdea.fromJson(Map<String, dynamic> json) => DesignIdea(
        ideaId: _string(json['ideaId']),
        status: _string(json['status']),
        category: _optionalString(json['category']),
        fabricPhotoUrl: _optionalString(json['fabricPhotoUrl']),
        answers: _maps(json['answers']).map(DesignAnswer.fromJson).toList(),
        fabric: json['fabric'] is Map
            ? FabricAnalysis.fromJson(Map<String, dynamic>.from(json['fabric']))
            : null,
        conceptStatus: ConceptStatus.parse(json['conceptStatus']),
        conceptsRequested: (json['conceptsRequested'] as num?)?.toInt() ?? 0,
        options: _maps(json['options']).map(DesignOption.fromJson).toList(),
        chosenOptionId: _optionalString(json['chosenOptionId']),
        spec: DesignSpec.tryParse(json['spec']),
      );
}

/// What the custom request form is prefilled with when a concept design leads
/// into a custom request for matched tailors to quote.
class DesignIdeaRequestDraft {
  final String ideaId;
  final String category;
  final String title;
  final String description;
  final String? imageUrl;

  const DesignIdeaRequestDraft({
    required this.ideaId,
    required this.category,
    required this.title,
    required this.description,
    this.imageUrl,
  });

  factory DesignIdeaRequestDraft.fromIdea(DesignIdea idea, DesignSpec spec) {
    final details = spec.answers.map((a) => a.answer.toLowerCase()).join(', ');
    final description = StringBuffer(
      'Please make the "${spec.title}" from my design ideas using my fabric.',
    );
    if (details.isNotEmpty) description.write(' Details: $details.');
    return DesignIdeaRequestDraft(
      ideaId: idea.ideaId,
      category: spec.category,
      title: '${spec.title} from my fabric',
      description: description.toString(),
      imageUrl: spec.imageUrl,
    );
  }
}
