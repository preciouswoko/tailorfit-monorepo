import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/design_ideas/domain/entities/design_idea_entities.dart';
import 'package:tailorfit_mobile/features/design_ideas/domain/repositories/design_idea_repository.dart';
import 'package:tailorfit_mobile/features/design_ideas/presentation/pages/fabric_design_ideas_page.dart';
import 'package:tailorfit_mobile/features/design_ideas/presentation/state/design_ideas_controller.dart';

class _Repo implements DesignIdeaRepository {
  @override
  Future<DesignIdeaStart> start({required String contentType}) async =>
      DesignIdeaStart.fromJson({
        'ideaId': 'idea-1',
        'uploadUrl': 'https://r2.example/upload',
        'questionnaire': {
          'garments': [
            {'value': 'Gown', 'label': 'Gown'},
          ],
          'questions': const [],
          'maxQuestions': 5,
        },
      });

  @override
  Future<void> uploadFabricPhoto({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {}

  @override
  Future<DesignIdea> submit({
    required String ideaId,
    required String category,
    required Map<String, String> answers,
  }) async =>
      DesignIdea.fromJson({
        'ideaId': 'idea-1',
        'status': 'Ready',
        'conceptStatus': 'Completed',
        'conceptsRequested': 1,
        'options': [
          {
            'optionId': 'opt-cat',
            'isConcept': false,
            'title': 'Emerald gown',
            'designId': 'design-9',
          },
          {
            'optionId': 'opt-con',
            'isConcept': true,
            'title': 'Gown concept',
          },
        ],
      });

  @override
  Future<DesignIdea> get(String ideaId) => throw UnimplementedError();

  @override
  Future<DesignIdea> choose({
    required String ideaId,
    required String optionId,
  }) =>
      throw UnimplementedError();
}

// A valid 1x1 PNG, so Image.memory can decode the fabric preview.
final _png = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
);

void main() {
  testWidgets('shows catalogue options and labels concepts', (tester) async {
    final container = ProviderContainer(
      overrides: [designIdeaRepositoryProvider.overrideWithValue(_Repo())],
    );
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: const MaterialApp(home: FabricDesignIdeasPage()),
      ),
    );
    expect(find.text('Take a photo'), findsOneWidget);

    final controller = container.read(designIdeasControllerProvider.notifier);
    await tester.runAsync(
      () => controller.usePhoto(_png, 'image/png'),
    );
    await tester.pump();
    expect(find.text('What would you like made?'), findsOneWidget);

    await tester.tap(find.text('Gown'));
    await tester.pump();
    await tester.tap(find.text('Show design ideas'));
    await tester.runAsync(() => Future<void>.delayed(Duration.zero));
    await tester.pump();

    expect(find.text('Your design ideas'), findsOneWidget);
    expect(find.text('Emerald gown'), findsOneWidget);
    expect(find.text('Gown concept'), findsOneWidget);
    expect(find.text('AI concept'), findsOneWidget);
  });
}
