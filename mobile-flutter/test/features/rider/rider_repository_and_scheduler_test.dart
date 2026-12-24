import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/rider/data/datasources/rider_remote_datasource.dart';
import 'package:tailorfit_mobile/features/rider/data/repositories/rider_repository_impl.dart';
import 'package:tailorfit_mobile/features/rider/data/services/geolocator_rider_location_service.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/repositories/rider_repository.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_location_ping_scheduler.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_location_service.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_trip_stepper.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_location_ping_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_profile_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_trips_provider.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

class _StubAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions options) handler;

  _StubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) =>
      handler(options);

  @override
  void close({bool force = false}) {}
}

ResponseBody _jsonResponse(
  Object body, {
  int statusCode = 200,
  Map<String, List<String>>? extraHeaders,
}) {
  return ResponseBody.fromString(
    jsonEncode(body),
    statusCode,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
      ...?extraHeaders,
    },
  );
}

void main() {
  group('RiderRepositoryImpl', () {
    test(
        'handles 404 profile, save, unauthenticated R2 doc upload, online 409, location 429, offers, trips, and handovers',
        () async {
      var profileCalls = 0;
      var pingCalls = 0;
      var photoCalls = 0;
      var handoverCalls = 0;
      Map<String, dynamic>? savedProfileBody;
      Map<String, dynamic>? uploadHeaders;
      String? uploadContentType;

      final apiDio = Dio(BaseOptions(baseUrl: 'https://api.example'));
      final uploadDio = Dio();

      uploadDio.httpClientAdapter = _StubAdapter((options) async {
        uploadHeaders = Map<String, dynamic>.from(options.headers);
        uploadContentType = options.contentType;
        return ResponseBody.fromString('', 200);
      });

      apiDio.httpClientAdapter = _StubAdapter((options) async {
        if (options.path == '/api/riders/me' && options.method == 'GET') {
          profileCalls++;
          if (profileCalls == 1) {
            return _jsonResponse({'error': 'Not found'}, statusCode: 404);
          }
          return _jsonResponse({
            'riderId': 'r-1',
            'userId': 'u-1',
            'vehicleType': 'Motorcycle',
            'plateNumber': 'LSD-123-AA',
            'licenceNumber': 'LIC-9988',
            'licenceExpiry': '2028-06-30',
            'city': 'Lagos',
            'countryCode': 'NG',
            'status': 'Draft',
            'isOnline': false,
            'documents': [],
            'missingDocuments': ['LicencePhoto', 'VehiclePhoto'],
            'createdAtUtc': '2026-12-10T08:00:00Z',
            'updatedAtUtc': '2026-12-10T08:00:00Z',
          });
        }
        if (options.path == '/api/riders/me' && options.method == 'PUT') {
          savedProfileBody = Map<String, dynamic>.from(options.data as Map);
          return _jsonResponse({
            'riderId': 'r-1',
            'userId': 'u-1',
            'vehicleType': 'Motorcycle',
            'plateNumber': 'LSD-123-AA',
            'licenceNumber': 'LIC-9988',
            'licenceExpiry': '2028-06-30',
            'city': 'Lagos',
            'countryCode': 'NG',
            'status': 'Draft',
            'isOnline': false,
            'documents': [],
            'missingDocuments': ['LicencePhoto', 'VehiclePhoto'],
            'createdAtUtc': '2026-12-10T08:00:00Z',
            'updatedAtUtc': '2026-12-10T08:00:00Z',
          });
        }
        if (options.path == '/api/riders/me/documents' &&
            options.method == 'POST') {
          return _jsonResponse(
            {
              'documentId': 'doc-1',
              'type': 'LicencePhoto',
              'uploadUrl': 'https://r2.example/upload/doc-1',
            },
            statusCode: 201,
          );
        }
        if (options.path == '/api/riders/me/online') {
          return _jsonResponse(
            {'error': 'Add 2 guarantors before going online.'},
            statusCode: 409,
          );
        }
        if (options.path == '/api/riders/me/location') {
          pingCalls++;
          if (pingCalls == 1) {
            return _jsonResponse({
              'riderId': 'r-1',
              'acceptedAtUtc': '2026-12-12T10:00:00Z',
              'nextPingAfterUtc': '2026-12-12T10:00:10Z',
            });
          }
          if (pingCalls == 2) {
            return _jsonResponse(
              {
                'error': 'Too soon',
                'nextPingAfterUtc': '2026-12-12T10:00:25Z',
              },
              statusCode: 429,
            );
          }
          return _jsonResponse({'error': 'Offline'}, statusCode: 409);
        }
        if (options.path == '/api/riders/me/offers') {
          return _jsonResponse([
            {
              'offerId': 'off-1',
              'tripId': 'trip-1',
              'orderId': 'ord-1',
              'kind': 'MaterialPickup',
              'fromArea': 'Lekki Phase 1',
              'toArea': 'Victoria Island',
              'distanceMeters': 4500,
              'riderPayMinor': 180000,
              'currency': 'NGN',
              'offeredAtUtc': '2026-12-12T10:00:00Z',
              'expiresAtUtc': '2026-12-12T10:00:30Z',
            },
          ]);
        }
        if (options.path == '/api/riders/me/offers/off-1/accept') {
          return _jsonResponse({
            'offerId': 'off-1',
            'status': 'Accepted',
            'trip': {
              'tripId': 'trip-1',
              'orderId': 'ord-1',
              'kind': 'MaterialPickup',
              'status': 'Assigned',
              'fromArea': 'Lekki Phase 1',
              'toArea': 'Victoria Island',
              'distanceMeters': 4500,
              'riderPayMinor': 180000,
              'currency': 'NGN',
              'assignedAtUtc': '2026-12-12T10:00:12Z',
              'nextHandover': 'Pickup',
              'nextHandoverNeedsPin': true,
              'stops': [
                {
                  'stage': 'Pickup',
                  'party': 'Customer',
                  'name': 'Ada Okafor',
                  'addressLine': '12 Admiralty Way',
                  'city': 'Lagos',
                  'region': 'Lagos',
                  'countryCode': 'NG',
                  'directions': 'Blue gate',
                  'phoneNumber': '+2348012345678',
                  'latitude': 6.44,
                  'longitude': 3.47,
                },
                {
                  'stage': 'Dropoff',
                  'party': 'Tailor',
                  'name': 'Aso Oke Atelier',
                  'addressLine': '14 Adeola Odeku St',
                  'city': 'Lagos',
                  'countryCode': 'NG',
                  'directions': null,
                  'phoneNumber': null,
                  'latitude': 6.43,
                  'longitude': 3.42,
                },
              ],
            },
          });
        }
        if (options.path ==
            '/api/riders/me/trips/trip-1/handovers/pickup/photo') {
          photoCalls++;
          if (photoCalls == 1) {
            return _jsonResponse({
              'photoKey': 'handovers/trip-1/pickup.jpg',
              'uploadUrl': 'https://r2.example/upload/photo-1',
            });
          }
          return _jsonResponse({'error': 'Storage down'}, statusCode: 503);
        }
        if (options.path == '/api/riders/me/trips/trip-1/handovers/pickup') {
          handoverCalls++;
          if (handoverCalls == 1) {
            return _jsonResponse(
              {'error': 'Wrong code. 3 tries left.'},
              statusCode: 400,
            );
          }
          if (handoverCalls == 2) {
            return _jsonResponse(
              {
                'error': 'Too many wrong codes.',
                'handoverLockedUntilUtc': '2026-12-12T10:30:00Z',
              },
              statusCode: 429,
            );
          }
          return _jsonResponse({
            'tripId': 'trip-1',
            'orderId': 'ord-1',
            'kind': 'MaterialPickup',
            'status': 'Assigned',
            'fromArea': 'Lekki Phase 1',
            'toArea': 'Victoria Island',
            'distanceMeters': 4500,
            'riderPayMinor': 180000,
            'currency': 'NGN',
            'assignedAtUtc': '2026-12-12T10:00:12Z',
            'nextHandover': 'Dropoff',
            'pickedUpAtUtc': '2026-12-12T10:15:00Z',
            'nextHandoverNeedsPin': true,
            'stops': [],
          });
        }
        return _jsonResponse({}, statusCode: 404);
      });

      final repo = RiderRepositoryImpl(
        RiderRemoteDatasource(apiDio, uploadDio: uploadDio),
      );

      // 404 returns null
      expect(await repo.getMyProfile(), isNull);
      final profile = await repo.getMyProfile();
      expect(profile?.missingDocuments, [
        RiderDocumentType.licencePhoto,
        RiderDocumentType.vehiclePhoto,
      ]);

      // saveMyProfile formats date YYYY-MM-DD and uppercases countryCode
      await repo.saveMyProfile(
        SaveRiderProfileInput(
          vehicleType: VehicleType.motorcycle,
          plateNumber: 'LSD-123-AA',
          licenceNumber: 'LIC-9988',
          licenceExpiry: DateTime(2028, 6, 30),
          city: 'Lagos',
          countryCode: 'ng',
        ),
      );
      expect(savedProfileBody?['licenceExpiry'], '2028-06-30');
      expect(savedProfileBody?['countryCode'], 'NG');

      // Upload puts raw bytes with Content-Type and NO Authorization header
      await repo.uploadDocument(
        type: RiderDocumentType.licencePhoto,
        bytes: Uint8List.fromList([1, 2, 3]),
        contentType: 'image/jpeg',
      );
      expect(uploadContentType, 'image/jpeg');
      expect(uploadHeaders?.containsKey('Authorization'), isFalse);

      // goOnline 409 carries server message
      await expectLater(
        repo.goOnline,
        throwsA(
          isA<ConflictFailure>().having(
            (e) => e.message,
            'message',
            'Add 2 guarantors before going online.',
          ),
        ),
      );

      // Location ping 200, 429 with nextPingAfterUtc, 409
      final ping = await repo.sendLocationPing(latitude: 6.45, longitude: 3.4);
      expect(ping.nextPingAfterUtc, DateTime.utc(2026, 12, 12, 10, 0, 10));
      await expectLater(
        () => repo.sendLocationPing(latitude: 6.45, longitude: 3.4),
        throwsA(
          isA<RiderLocationRateLimitedFailure>().having(
            (e) => e.nextPingAfterUtc,
            'nextPingAfterUtc',
            DateTime.utc(2026, 12, 12, 10, 0, 25),
          ),
        ),
      );
      await expectLater(
        () => repo.sendLocationPing(latitude: 6.45, longitude: 3.4),
        throwsA(isA<ConflictFailure>()),
      );

      // Offers & Accept with stops (customer has phone, tailor phone is null)
      final offers = await repo.listOffers();
      expect(offers.single.riderKindLabel, 'Fabric pickup');
      final answer = await repo.acceptOffer('off-1');
      expect(answer.trip?.stops, hasLength(2));
      expect(answer.trip?.stops?[0].hasPhoneNumber, isTrue);
      expect(answer.trip?.stops?[1].hasPhoneNumber, isFalse);
      expect(answer.trip?.stops?[1].directions, isNull);

      // Handover photo 200 + 503
      final photoKey = await repo.uploadHandoverPhoto(
        tripId: 'trip-1',
        stage: HandoverStage.pickup,
        bytes: Uint8List.fromList([9, 8, 7]),
        contentType: 'image/heic',
      );
      expect(photoKey, 'handovers/trip-1/pickup.jpg');
      await expectLater(
        () => repo.uploadHandoverPhoto(
          tripId: 'trip-1',
          stage: HandoverStage.pickup,
          bytes: Uint8List.fromList([9, 8, 7]),
          contentType: 'image/jpeg',
        ),
        throwsA(isA<ServerFailure>().having((e) => e.statusCode, 'code', 503)),
      );

      // Handover confirm 400 (tries left), 429 (lock timestamp), 200 (updated trip)
      await expectLater(
        () => repo.confirmHandover(
          tripId: 'trip-1',
          stage: HandoverStage.pickup,
          input: const ConfirmHandoverInput(code: '0000'),
        ),
        throwsA(
          isA<ValidationFailure>().having(
            (e) => e.message,
            'message',
            contains('3 tries left'),
          ),
        ),
      );
      await expectLater(
        () => repo.confirmHandover(
          tripId: 'trip-1',
          stage: HandoverStage.pickup,
          input: const ConfirmHandoverInput(code: '0000'),
        ),
        throwsA(
          isA<HandoverLockedFailure>().having(
            (e) => e.handoverLockedUntilUtc,
            'lockedUntil',
            DateTime.utc(2026, 12, 12, 10, 30),
          ),
        ),
      );
      final updatedTrip = await repo.confirmHandover(
        tripId: 'trip-1',
        stage: HandoverStage.pickup,
        input: const ConfirmHandoverInput(
          code: '4821',
          photoKey: 'handovers/trip-1/pickup.jpg',
          latitude: 6.44,
          longitude: 3.47,
        ),
      );
      expect(updatedTrip.nextHandover, HandoverStage.dropoff);
      expect(updatedTrip.isCarryingGoods, isTrue);
    });

    test('ConfirmHandoverInput sends both coordinates or neither', () {
      const onlyLat = ConfirmHandoverInput(code: '1234', latitude: 6.44);
      expect(onlyLat.toJson().containsKey('latitude'), isFalse);
      expect(onlyLat.toJson().containsKey('longitude'), isFalse);

      const both = ConfirmHandoverInput(
        code: '1234',
        latitude: 6.44,
        longitude: 3.47,
      );
      expect(both.toJson()['latitude'], 6.44);
      expect(both.toJson()['longitude'], 3.47);
    });
  });

  group('RiderLocationPingScheduler', () {
    test(
        'spaces pings at interval, backs off on 429 nextPingAfterUtc, and stops on 409/offline',
        () async {
      final timestamps = <DateTime>[];
      var callCount = 0;
      String? forcedOfflineMsg;

      final scheduler = RiderLocationPingScheduler(
        interval: const Duration(milliseconds: 30),
        getCoords: () async =>
            const RiderCoords(latitude: 6.45, longitude: 3.4),
        sendPing: (lat, lng) async {
          callCount++;
          timestamps.add(DateTime.now().toUtc());
          if (callCount == 2) {
            throw RiderLocationRateLimitedFailure(
              'Too soon',
              nextPingAfterUtc:
                  DateTime.now().toUtc().add(const Duration(milliseconds: 110)),
            );
          }
          if (callCount == 3) {
            throw const ConflictFailure('You are offline on the server.');
          }
          return RiderLocationPingResult(
            riderId: 'r-1',
            acceptedAtUtc: DateTime.now().toUtc(),
            nextPingAfterUtc: DateTime.now().toUtc(),
          );
        },
        onServerForcedOffline: (msg) => forcedOfflineMsg = msg,
      );
      addTearDown(scheduler.dispose);

      scheduler.start();
      await Future<void>.delayed(const Duration(milliseconds: 280));

      expect(callCount, 3);
      expect(forcedOfflineMsg, 'You are offline on the server.');
      expect(scheduler.isRunning, isFalse);

      // Verify back-off between call 2 (429) and call 3 was >= 90ms
      final backoffMs = timestamps[2].difference(timestamps[1]).inMilliseconds;
      expect(backoffMs, greaterThanOrEqualTo(85));

      // Verify no more pings fire after stopping
      await Future<void>.delayed(const Duration(milliseconds: 80));
      expect(callCount, 3);
    });

    test('stop cancels pings immediately when rider goes offline', () async {
      var calls = 0;
      final scheduler = RiderLocationPingScheduler(
        interval: const Duration(milliseconds: 25),
        getCoords: () async =>
            const RiderCoords(latitude: 6.45, longitude: 3.4),
        sendPing: (lat, lng) async {
          calls++;
          return RiderLocationPingResult(
            riderId: 'r-1',
            acceptedAtUtc: DateTime.now().toUtc(),
            nextPingAfterUtc: DateTime.now().toUtc(),
          );
        },
      );
      addTearDown(scheduler.dispose);

      scheduler.start();
      await Future<void>.delayed(const Duration(milliseconds: 10));
      scheduler.stop();
      final countAtStop = calls;
      await Future<void>.delayed(const Duration(milliseconds: 80));
      expect(calls, countAtStop);
    });
  });

  group('buildRiderTripSteps & NotificationRouteResolver rider routes', () {
    RiderTrip tripWith({
      RiderTripStatus status = RiderTripStatus.assigned,
      HandoverStage? nextHandover,
      DateTime? pickedUpAtUtc,
      DateTime? droppedOffAtUtc,
    }) {
      return RiderTrip(
        tripId: 'trip-1',
        orderId: 'ord-1',
        kind: TripKind.delivery,
        status: status,
        fromArea: 'VI',
        toArea: 'Lekki',
        distanceMeters: 5000,
        riderPayMinor: 200000,
        currency: 'NGN',
        assignedAtUtc: DateTime.utc(2026, 12, 12, 10),
        nextHandover: nextHandover,
        pickedUpAtUtc: pickedUpAtUtc,
        droppedOffAtUtc: droppedOffAtUtc,
      );
    }

    test('derives 4-step bar strictly from nextHandover and timestamps', () {
      final atPickup = buildRiderTripSteps(
        tripWith(nextHandover: HandoverStage.pickup),
      );
      expect(atPickup.map((s) => s.state).toList(), [
        RiderTripStepState.completed,
        RiderTripStepState.current,
        RiderTripStepState.upcoming,
        RiderTripStepState.upcoming,
      ]);

      final inTransit = buildRiderTripSteps(
        tripWith(
          nextHandover: HandoverStage.dropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10, 15),
        ),
      );
      expect(inTransit.map((s) => s.state).toList(), [
        RiderTripStepState.completed,
        RiderTripStepState.completed,
        RiderTripStepState.current,
        RiderTripStepState.upcoming,
      ]);

      final delivered = buildRiderTripSteps(
        tripWith(
          status: RiderTripStatus.completed,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10, 15),
          droppedOffAtUtc: DateTime.utc(2026, 12, 12, 10, 45),
        ),
      );
      expect(
        delivered.every((s) => s.state == RiderTripStepState.completed),
        isTrue,
      );
    });

    test(
        'routes rider notifications by tripId and orderId only for UserRole.rider',
        () {
      expect(
        NotificationRouteResolver.routeForTitle(
          'New delivery job',
          UserRole.rider,
          tripId: 'trip-99',
        ),
        '/rider?tab=trips&offerTripId=trip-99',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'New trip assigned',
          UserRole.rider,
          tripId: 'trip-77',
        ),
        '/rider/trips/trip-77',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Order disputed',
          UserRole.rider,
          orderId: 'ord-55',
        ),
        '/rider?tab=trips&orderId=ord-55',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Trip reassigned',
          UserRole.rider,
        ),
        '/rider?tab=trips',
      );
      // Customer and tailor never receive rider routes
      expect(
        NotificationRouteResolver.routeForTitle(
          'New delivery job',
          UserRole.customer,
          tripId: 'trip-99',
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'New trip assigned',
          UserRole.tailor,
          tripId: 'trip-77',
        ),
        isNull,
      );
    });
  });

  group('RiderLocationPingBinder & stale location cache', () {
    test(
        'does not ping when offline with an active trip, and sends at most 1 ping on server-offline 409 without looping',
        () async {
      var pingCount = 0;
      var serverIsOnline = false;

      final repo = _BinderTestRiderRepo(
        onGetProfile: () async => _binderProfile(isOnline: serverIsOnline),
        onSendPing: () async {
          pingCount++;
          serverIsOnline = false;
          throw const ConflictFailure('The rider is offline; go online first.');
        },
        activeTrips: [_binderActiveTrip()],
      );

      final container = ProviderContainer(
        overrides: [
          authControllerProvider.overrideWith(_RiderAuthController.new),
          riderRepositoryProvider.overrideWithValue(repo),
          riderLocationServiceProvider.overrideWithValue(
            _FixedCoordsLocationService(),
          ),
          riderPingIntervalProvider
              .overrideWithValue(const Duration(milliseconds: 25)),
        ],
      );
      addTearDown(container.dispose);

      // Load trips and profile while offline with an active trip
      container.read(riderLocationPingBinderProvider);
      await container.read(riderTripsListControllerProvider.notifier).refresh();
      await container.read(riderProfileControllerProvider.notifier).load();
      await Future<void>.delayed(const Duration(milliseconds: 90));

      expect(container.read(riderTripsListControllerProvider).hasActiveTrip,
          isTrue);
      expect(container.read(riderProfileControllerProvider).isOnline, isFalse);
      expect(
        pingCount,
        0,
        reason: 'Offline rider with an active trip must never ping',
      );

      // Now rider goes online, then server rejects the first ping with 409 and marks offline
      serverIsOnline = true;
      await container.read(riderProfileControllerProvider.notifier).goOnline();
      await Future<void>.delayed(const Duration(milliseconds: 120));

      expect(
        pingCount,
        1,
        reason: '409 offline must stop immediately without a tight retry loop',
      );
      expect(container.read(riderProfileControllerProvider).isOnline, isFalse);
      expect(
        container.read(riderProfileControllerProvider).forcedOfflineMessage,
        'The rider is offline; go online first.',
      );
    });

    test(
        'concurrent-write 409 when profile is still online does not show forced offline and backs off',
        () async {
      var pingCount = 0;
      final repo = _BinderTestRiderRepo(
        onGetProfile: () async => _binderProfile(isOnline: true),
        onSendPing: () async {
          pingCount++;
          if (pingCount == 1) {
            throw const ConflictFailure('Changed concurrently.');
          }
          return RiderLocationPingResult(
            riderId: 'r-1',
            acceptedAtUtc: DateTime.now().toUtc(),
            nextPingAfterUtc: DateTime.now().toUtc(),
          );
        },
      );

      final container = ProviderContainer(
        overrides: [
          authControllerProvider.overrideWith(_RiderAuthController.new),
          riderRepositoryProvider.overrideWithValue(repo),
          riderLocationServiceProvider.overrideWithValue(
            _FixedCoordsLocationService(),
          ),
          riderPingIntervalProvider
              .overrideWithValue(const Duration(milliseconds: 45)),
        ],
      );
      addTearDown(container.dispose);

      container.read(riderLocationPingBinderProvider);
      await container.read(riderProfileControllerProvider.notifier).load();
      await Future<void>.delayed(const Duration(milliseconds: 120));

      expect(
        container.read(riderProfileControllerProvider).forcedOfflineMessage,
        isNull,
      );
      expect(container.read(riderProfileControllerProvider).isOnline, isTrue);
      expect(pingCount, greaterThanOrEqualTo(2));
    });

    test('GeolocatorRiderLocationService expires cached stream fix after 30s',
        () {
      var clock = DateTime.utc(2026, 12, 12, 10, 0, 0);
      final service = GeolocatorRiderLocationService(nowUtc: () => clock);

      service.recordStreamFixForTesting(
        const RiderCoords(latitude: 6.45, longitude: 3.40),
        clock,
      );
      clock = clock.add(const Duration(seconds: 25));
      expect(service.freshCachedFix()?.latitude, 6.45);

      clock = clock.add(const Duration(seconds: 10));
      expect(service.freshCachedFix(), isNull);
    });
  });
}

class _RiderAuthController extends AuthController {
  @override
  AuthState build() => AuthState(
        status: AuthStatus.authenticated,
        session: AuthSession(
          userId: 'u-rider',
          email: 'rider@tailorfit.ng',
          role: UserRole.rider,
          accessToken: 'test-access',
          refreshToken: 'test-refresh',
          accessTokenExpiresAtUtc: DateTime.utc(2027, 1, 1),
        ),
      );
}

class _FixedCoordsLocationService implements RiderLocationService {
  @override
  Future<RiderLocationPermissionState> checkPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderLocationPermissionState> requestPermission() async =>
      RiderLocationPermissionState.granted;

  @override
  Future<RiderCoords?> getCurrentCoordinates() async =>
      const RiderCoords(latitude: 6.45, longitude: 3.40);

  @override
  Future<void> startForegroundSession() async {}

  @override
  Future<void> stopForegroundSession() async {}
}

RiderProfile _binderProfile({required bool isOnline}) => RiderProfile(
      riderId: 'r-1',
      userId: 'u-rider',
      vehicleType: VehicleType.motorcycle,
      plateNumber: 'LSD-123-AA',
      licenceNumber: 'LIC-9988',
      licenceExpiry: DateTime(2028, 6, 30),
      city: 'Lagos',
      countryCode: 'NG',
      status: RiderVerificationStatus.verified,
      isOnline: isOnline,
      documents: const [],
      missingDocuments: const [],
      createdAtUtc: DateTime.utc(2026, 12, 10),
      updatedAtUtc: DateTime.utc(2026, 12, 12),
    );

RiderTrip _binderActiveTrip() => RiderTrip(
      tripId: 'trip-1',
      orderId: 'ord-1',
      kind: TripKind.delivery,
      status: RiderTripStatus.assigned,
      fromArea: 'VI',
      toArea: 'Lekki',
      distanceMeters: 4200,
      riderPayMinor: 180000,
      currency: 'NGN',
      assignedAtUtc: DateTime.utc(2026, 12, 12, 10),
      nextHandover: HandoverStage.pickup,
    );

class _BinderTestRiderRepo implements RiderRepository {
  final Future<RiderProfile?> Function() onGetProfile;
  final Future<RiderLocationPingResult> Function() onSendPing;
  final List<RiderTrip> activeTrips;

  _BinderTestRiderRepo({
    required this.onGetProfile,
    required this.onSendPing,
    this.activeTrips = const [],
  });

  @override
  Future<List<GoodsToPassOn>> listGoodsToPassOn() async => const [];

  @override
  Future<RiderProfile?> getMyProfile() => onGetProfile();

  @override
  Future<RiderProfile> goOnline() async => _binderProfile(isOnline: true);

  @override
  Future<RiderProfile> goOffline() async => _binderProfile(isOnline: false);

  @override
  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  }) =>
      onSendPing();

  @override
  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      RiderTripPage(
        items: group == RiderTripGroup.active ? activeTrips : const [],
        page: page,
        pageSize: pageSize,
        total: group == RiderTripGroup.active ? activeTrips.length : 0,
      );

  @override
  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input) =>
      throw UnimplementedError();

  @override
  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  }) async {}

  @override
  Future<void> deleteDocument(String documentId) async {}

  @override
  Future<RiderProfile> submitKyc() => throw UnimplementedError();

  @override
  Future<List<RiderTripOffer>> listOffers() async => const [];

  @override
  Future<TripOfferAnswer> acceptOffer(String offerId) =>
      throw UnimplementedError();

  @override
  Future<TripOfferAnswer> declineOffer(String offerId) =>
      throw UnimplementedError();

  @override
  Future<RiderTrip> getTrip(String tripId) => throw UnimplementedError();

  @override
  Future<String> uploadHandoverPhoto({
    required String tripId,
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  }) =>
      throw UnimplementedError();

  @override
  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {}

  @override
  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}
