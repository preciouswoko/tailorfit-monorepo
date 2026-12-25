import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/tailor_orders/presentation/widgets/order_lengths_card.dart';

void main() {
  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  Future<void> show(WidgetTester tester, Map<String, dynamic> json) =>
      tester.pumpWidget(
        MaterialApp(
          home: Scaffold(
            body: OrderLengthsCard(
              lengths: TailorOrderModels.parseLengths(json)!,
            ),
          ),
        ),
      );

  testWidgets('A scan order shows the style with its estimated length',
      (tester) async {
    await show(tester, {
      'topHem': 'Knee',
      'topLengthCm': 100.1,
      'trouserHem': null,
      'trouserLengthCm': null,
    });

    expect(
      find.text(
        'Top, dress or gown: Knee, about 100.1 cm from the nape of the neck',
      ),
      findsOneWidget,
    );
    expect(find.textContaining('Trousers or skirt'), findsNothing);
    expect(find.textContaining('estimated from a body scan'), findsOneWidget);
  });

  testWidgets('An order with typed measurements shows the style alone',
      (tester) async {
    await show(tester, {'trouserHem': 'Ankle'});

    expect(find.text('Trousers or skirt: Ankle'), findsOneWidget);
    expect(find.textContaining('estimated'), findsNothing);
  });

  test('No choice means no lengths', () {
    expect(TailorOrderModels.parseLengths(null), isNull);
    expect(TailorOrderModels.parseLengths({'topHem': null}), isNull);
  });
}
