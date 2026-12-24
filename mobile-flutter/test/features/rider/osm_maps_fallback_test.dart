import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/widgets/map_pin_view.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/widgets/live_tracking_map.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/presentation/widgets/rider_trip_map.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'LiveTrackingMap renders OpenStreetMap when Google Maps key is unset and coordinates exist',
      (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: LiveTrackingMap(
              tripId: 'trip-1',
              riderLocation: RiderLocation(
                latitude: 6.45,
                longitude: 3.39,
                recordedAtUtc: DateTime.utc(2026, 12, 24, 12),
                ageSeconds: 5,
                isStale: false,
              ),
              customerLatitude: 6.48,
              customerLongitude: 3.38,
              customerPinTitle: 'Your delivery address',
              stageText: 'Rider bringing it to you',
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.byKey(const Key('live_tracking_osm_map_trip-1')),
      findsOneWidget,
    );
    expect(find.text('© OpenStreetMap'), findsOneWidget);
    expect(find.text('Rider'), findsOneWidget);
  });

  testWidgets(
      'LiveTrackingMap falls back to banner only when both rider and stop coordinates are missing',
      (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
        ],
        child: const MaterialApp(
          home: Scaffold(
            body: LiveTrackingMap(
              tripId: 'trip-empty',
              riderLocation: null,
              customerLatitude: null,
              customerLongitude: null,
              customerPinTitle: 'Your delivery address',
              stageText: 'Looking for a rider',
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.byKey(const Key('live_tracking_map_fallback_trip-empty')),
      findsOneWidget,
    );
  });

  testWidgets('MapPinView shows interactive OpenStreetMap and coordinate inputs',
      (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: SingleChildScrollView(
              child: MapPinView(
                fieldPrefix: 'delivery',
                latitude: 6.5244,
                longitude: 3.3792,
                onChanged: (_, __) {},
              ),
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('delivery_osm_map')), findsOneWidget);
    expect(find.byKey(const Key('delivery_latitude_field')), findsOneWidget);
    expect(find.byKey(const Key('delivery_longitude_field')), findsOneWidget);
  });

  testWidgets(
      'RiderTripMapCard renders OpenStreetMap route with Pickup and Drop-off pins and Navigate action',
      (tester) async {
    RiderTripStop? navigatedStop;
    const stops = [
      RiderTripStop(
        stage: HandoverStage.pickup,
        party: HandoverParty.tailor,
        name: 'Aso Atelier',
        addressLine: '12 Victoria Island',
        city: 'Lagos',
        countryCode: 'NG',
        latitude: 6.4281,
        longitude: 3.4219,
      ),
      RiderTripStop(
        stage: HandoverStage.dropoff,
        party: HandoverParty.customer,
        name: 'Ada Obi',
        addressLine: '18 Allen Avenue',
        city: 'Ikeja',
        countryCode: 'NG',
        latitude: 6.6018,
        longitude: 3.3515,
      ),
    ];

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
        ],
        child: MaterialApp(
          home: Scaffold(
            body: RiderTripMapCard(
              tripId: 'trip-9',
              stops: stops,
              nextHandover: HandoverStage.pickup,
              onNavigateNextStop: (stop) => navigatedStop = stop,
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('rider_trip_osm_map_trip-9')), findsOneWidget);
    expect(find.text('Pickup'), findsOneWidget);
    expect(find.text('Drop-off'), findsOneWidget);

    await tester.tap(find.byKey(const Key('rider_trip_map_navigate_trip-9')));
    await tester.pumpAndSettle();
    expect(navigatedStop?.name, 'Aso Atelier');
  });
}
