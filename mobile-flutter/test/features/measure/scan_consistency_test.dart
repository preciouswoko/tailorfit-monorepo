import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/measure/data/models/measurement_models.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/scan_consistency_widgets.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

Widget _host(Widget child) => MaterialApp(
      theme: AppTheme.light,
      home: Scaffold(body: SingleChildScrollView(child: child)),
    );

void main() {
  group('Scan result parsing (T39)', () {
    test('reads the measurements, the score and retake reasons', () {
      final result = MeasurementModels.parseScanResult({
        'scanId': 'SCN-1',
        'status': 'Completed',
        'isEstimate': true,
        'createdAtUtc': '2026-12-19T10:00:00Z',
        'consistencyScore': 48,
        'retakeRecommended': true,
        'retakeReasons': ['Waist came out 15% larger than your earlier scan.'],
        'measurements': {
          'chestCm': 96.0,
          'waistCm': 82.0,
          'hipsCm': 98.0,
          'shoulderCm': 44.0,
          'sleeveCm': 61.0,
          'neckCm': 38.0,
          'inseamCm': 79.0,
          'bicepCm': 31.0,
          'wristCm': 17.0,
          'backLengthCm': 43.0,
          'topLengthCm': 72.0,
          'outseamCm': 106.0,
          'thighCm': 55.0,
          'kneeCm': 38.0,
          'ankleCm': 23.0,
          'stomachCm': 88.0,
          'agbadaLengthCm': 120.0,
        },
      });

      expect(result.consistencyScore, 48);
      expect(result.retakeRecommended, isTrue);
      expect(result.retakeReasons, hasLength(1));
      final values = result.measurements!;
      expect(values.populatedCount, 17);
      expect(values.ankleCm, 23.0);
      expect(values.stomachCm, 88.0);
      expect(values.agbadaLengthCm, 120.0);
    });

    test('older scans without a score parse as first scans', () {
      final result = MeasurementModels.parseScanResult({
        'scanId': 'SCN-2',
        'status': 'Completed',
        'createdAtUtc': '2026-12-01T10:00:00Z',
        'measurements': {'chestCm': 96.0},
      });

      expect(result.consistencyScore, isNull);
      expect(result.retakeRecommended, isFalse);
      expect(result.retakeReasons, isEmpty);
      expect(result.measurements!.bicepCm, isNull);
    });
  });

  group('Scan consistency widgets', () {
    testWidgets('retake card shows the score, reasons and retake tips',
        (tester) async {
      final result = ScanResult(
        scanId: 'SCN-1',
        status: 'Completed',
        isEstimate: true,
        createdAtUtc: DateTime.utc(2026, 12, 19),
        consistencyScore: 48,
        retakeRecommended: true,
        retakeReasons: const [
          'Waist came out 15% larger than your earlier scan.',
        ],
      );

      await tester.pumpWidget(
        _host(ScanRetakeCard(result: result)),
      );

      expect(find.text('Please retake your scan'), findsOneWidget);
      expect(find.text('48/100'), findsOneWidget);
      expect(
        find.text('Waist came out 15% larger than your earlier scan.'),
        findsOneWidget,
      );
      expect(find.textContaining('did not use up'), findsOneWidget);
    });

    testWidgets('consistency note shows a passing score', (tester) async {
      await tester.pumpWidget(_host(const ScanConsistencyNote(score: 96)));

      expect(find.textContaining('Consistency 96/100'), findsOneWidget);
    });
  });

  test('tapping the retake notification opens the Measure tab', () {
    expect(
      NotificationRouteResolver.routeForTitle(
        'Please Retake Your Body Scan',
        UserRole.customer,
      ),
      NotificationRouteResolver.measurementsRoute,
    );
  });
}
