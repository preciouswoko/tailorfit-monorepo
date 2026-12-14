enum PopupKind {
  graphic,
  questionnaire;

  static PopupKind fromApi(String? raw) {
    return switch (raw?.trim().toLowerCase()) {
      'questionnaire' => PopupKind.questionnaire,
      _ => PopupKind.graphic,
    };
  }
}

enum PopupQuestionKind {
  singleChoice,
  multipleChoice,
  rating,
  text;

  static PopupQuestionKind fromApi(String? raw) {
    return switch (raw?.trim().toLowerCase()) {
      'singlechoice' => PopupQuestionKind.singleChoice,
      'multiplechoice' => PopupQuestionKind.multipleChoice,
      'rating' => PopupQuestionKind.rating,
      _ => PopupQuestionKind.text,
    };
  }
}

class PopupQuestion {
  final String id;
  final String prompt;
  final PopupQuestionKind kind;
  final List<String> options;
  final bool required;

  const PopupQuestion({
    required this.id,
    required this.prompt,
    required this.kind,
    this.options = const [],
    this.required = true,
  });

  static PopupQuestion fromJson(Map<String, dynamic> json) => PopupQuestion(
        id: json['id']?.toString() ?? '',
        prompt: json['prompt']?.toString() ?? '',
        kind: PopupQuestionKind.fromApi(json['kind']?.toString()),
        options: (json['options'] as List<dynamic>? ?? const [])
            .map((e) => e.toString())
            .where((e) => e.isNotEmpty)
            .toList(),
        required: json['required'] != false,
      );
}

class PopupAnswerInput {
  final String questionId;
  final List<String> selectedOptions;
  final int? ratingValue;
  final String? textValue;

  const PopupAnswerInput({
    required this.questionId,
    this.selectedOptions = const [],
    this.ratingValue,
    this.textValue,
  });

  Map<String, dynamic> toJson() => {
        'questionId': questionId,
        if (selectedOptions.isNotEmpty) 'selectedOptions': selectedOptions,
        if (ratingValue != null) 'ratingValue': ratingValue,
        if (textValue != null && textValue!.trim().isNotEmpty)
          'textValue': textValue!.trim(),
      };
}

class AppPopup {
  final String popupId;
  final String name;
  final PopupKind kind;
  final String? imageUrl;
  final List<PopupQuestion> questions;
  final String? title;
  final String? body;
  final String? ctaLabel;
  final String? ctaRoute;

  const AppPopup({
    required this.popupId,
    required this.name,
    this.kind = PopupKind.graphic,
    this.imageUrl,
    this.questions = const [],
    this.title,
    this.body,
    this.ctaLabel,
    this.ctaRoute,
  });

  bool get isQuestionnaire =>
      kind == PopupKind.questionnaire && questions.isNotEmpty;

  bool get hasCta =>
      ctaLabel != null &&
      ctaLabel!.trim().isNotEmpty &&
      ctaRoute != null &&
      ctaRoute!.trim().startsWith('/') &&
      !ctaRoute!.trim().startsWith('//');

  static AppPopup fromJson(Map<String, dynamic> json) => AppPopup(
        popupId: json['popupId']?.toString() ?? '',
        name: json['name']?.toString() ?? '',
        kind: PopupKind.fromApi(json['kind']?.toString()),
        imageUrl: json['imageUrl']?.toString(),
        questions: (json['questions'] as List<dynamic>? ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(PopupQuestion.fromJson)
            .where((q) => q.id.isNotEmpty)
            .toList(),
        title: json['title']?.toString(),
        body: json['body']?.toString(),
        ctaLabel: json['ctaLabel']?.toString(),
        ctaRoute: json['ctaRoute']?.toString(),
      );
}
