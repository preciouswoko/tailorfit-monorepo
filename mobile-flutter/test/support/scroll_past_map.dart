import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

/// Scrolls the page's own list until [target] is built and on screen.
///
/// `scrollUntilVisible` drags from the middle of the list, so it gets stuck on
/// checkout as soon as the delivery map is there: the map takes the drag.
Future<void> scrollPastMapTo(
  WidgetTester tester,
  Finder target, {
  double step = 250,
  Finder? scrollable,
}) async {
  final position = tester
      .state<ScrollableState>(scrollable ?? find.byType(Scrollable).first)
      .position;
  for (var i = 0; i < 50 && target.evaluate().isEmpty; i++) {
    position.jumpTo(
      (position.pixels + step)
          .clamp(position.minScrollExtent, position.maxScrollExtent),
    );
    await tester.pump();
  }
  await tester.ensureVisible(target);
  await tester.pumpAndSettle();
}
