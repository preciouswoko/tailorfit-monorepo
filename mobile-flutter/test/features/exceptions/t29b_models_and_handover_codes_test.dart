import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/earnings/data/models/earnings_models.dart';
import 'package:tailorfit_mobile/features/earnings/domain/entities/earnings_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_trip_stepper.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

TripTracking _trip({
  required TripKind kind,
  TripStage stage = TripStage.headingToPickup,
  String? handoverCode = '4821',
  DateTime? pickedUpAtUtc,
  bool awaitingCustomer = false,
  bool returningToTailor = false,
}) {
  return TripTracking(
    tripId: 'trip-1',
    kind: kind,
    status: stage == TripStage.completed ? 'Completed' : 'Assigned',
    stage: stage,
    handoverCode: handoverCode,
    pickedUpAtUtc: pickedUpAtUtc,
    handovers: const [],
    awaitingCustomer: awaitingCustomer,
    returningToTailor: returningToTailor,
  );
}

RiderTrip _riderTrip({
  required TripKind kind,
  HandoverStage? nextHandover,
  List<RiderTripStop>? stops,
  RiderTripStatus status = RiderTripStatus.assigned,
}) {
  return RiderTrip(
    tripId: 'trip-1',
    orderId: 'ord-1',
    kind: kind,
    status: status,
    fromArea: 'Lekki',
    toArea: 'Victoria Island',
    distanceMeters: 4200,
    riderPayMinor: 180000,
    currency: 'NGN',
    assignedAtUtc: DateTime.utc(2026, 12, 12, 9),
    nextHandover: nextHandover,
    stops: stops,
  );
}

RiderTripStop _stop(HandoverStage stage, HandoverParty party) => RiderTripStop(
      stage: stage,
      party: party,
      name: party == HandoverParty.customer ? 'Ada Obi' : 'Aso Oke Atelier',
      addressLine: '14 Admiralty Way',
      city: 'Lagos',
      countryCode: 'NG',
      latitude: 6.45,
      longitude: 3.45,
    );

void main() {
  group('Handover code visibility matrix (Customer vs Tailor)', () {
    test('Customer sees code for MaterialPickup pickup (hidden after pickup)',
        () {
      expect(
        _trip(kind: TripKind.materialPickup, stage: TripStage.headingToPickup)
            .shouldShowCustomerHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.materialPickup,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowCustomerHandoverCode,
        isFalse,
      );
    });

    test(
        'Customer sees code for Return (remake collection) pickup (hidden after pickup)',
        () {
      expect(
        _trip(kind: TripKind.returnTrip, stage: TripStage.headingToPickup)
            .shouldShowCustomerHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.returnTrip,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowCustomerHandoverCode,
        isFalse,
      );
    });

    test(
        'Customer sees code for Delivery drop-off (hidden when returning to tailor or finished)',
        () {
      expect(
        _trip(
          kind: TripKind.delivery,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowCustomerHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.delivery,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
          returningToTailor: true,
        ).shouldShowCustomerHandoverCode,
        isFalse,
      );
      expect(
        _trip(kind: TripKind.delivery, stage: TripStage.completed)
            .shouldShowCustomerHandoverCode,
        isFalse,
      );
    });

    test(
        'Customer sees code for FabricReturn drop-off (hidden when returning to tailor)',
        () {
      expect(
        _trip(
          kind: TripKind.fabricReturn,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowCustomerHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.fabricReturn,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
          returningToTailor: true,
        ).shouldShowCustomerHandoverCode,
        isFalse,
      );
    });

    test('Tailor sees code for MaterialPickup drop-off and Return drop-off',
        () {
      expect(
        _trip(
          kind: TripKind.materialPickup,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.returnTrip,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowHandoverCode,
        isTrue,
      );
      expect(
        _trip(kind: TripKind.returnTrip, stage: TripStage.completed)
            .shouldShowHandoverCode,
        isFalse,
      );
    });

    test(
        'Tailor sees code for Delivery pickup (hidden after normal pickup, SHOWN when returningToTailor)',
        () {
      expect(
        _trip(kind: TripKind.delivery, stage: TripStage.headingToPickup)
            .shouldShowHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.delivery,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
          returningToTailor: false,
        ).shouldShowHandoverCode,
        isFalse,
      );
      expect(
        _trip(
          kind: TripKind.delivery,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
          returningToTailor: true,
        ).shouldShowHandoverCode,
        isTrue,
      );
    });

    test(
        'Tailor sees code for FabricReturn pickup (hidden after normal pickup, SHOWN when returningToTailor)',
        () {
      expect(
        _trip(kind: TripKind.fabricReturn, stage: TripStage.headingToPickup)
            .shouldShowHandoverCode,
        isTrue,
      );
      expect(
        _trip(
          kind: TripKind.fabricReturn,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
        ).shouldShowHandoverCode,
        isFalse,
      );
      expect(
        _trip(
          kind: TripKind.fabricReturn,
          stage: TripStage.headingToDropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10),
          returningToTailor: true,
        ).shouldShowHandoverCode,
        isTrue,
      );
    });

    test('Neither side shows handover code while AwaitingCustomer', () {
      final waiting = _trip(
        kind: TripKind.materialPickup,
        stage: TripStage.awaitingCustomer,
        awaitingCustomer: true,
      );
      expect(waiting.shouldShowCustomerHandoverCode, isFalse);
      expect(waiting.shouldShowHandoverCode, isFalse);
    });
  });

  group('TripKind & T29 model parsing with safe fallbacks', () {
    test('TripKind parses Return, FabricReturn, and unknown values safely', () {
      expect(TripKind.fromApi('Return'), TripKind.returnTrip);
      expect(TripKind.fromApi('Return').label, 'Remake collection');
      expect(TripKind.fromApi('FabricReturn'), TripKind.fabricReturn);
      expect(TripKind.fromApi('FabricReturn').label, 'Fabric return');
      expect(TripKind.fromApi('FutureTripKind'), TripKind.unknown);
      expect(TripKind.fromApi('FutureTripKind').label, 'Delivery trip');

      expect(
        riderTripKindLabel(TripKind.returnTrip),
        'Remake collection (customer → tailor)',
      );
      expect(
        riderTripKindLabel(TripKind.fabricReturn),
        'Fabric return (tailor → customer)',
      );
      expect(riderTripKindLabel(TripKind.unknown), 'Delivery trip');
    });

    test('OrderTimeline parses OrderExceptions and CompletionExtension', () {
      final timeline = TailorOrderModels.parseTimeline({
        'orderId': 'ord-99',
        'title': 'Royal Agbada',
        'status': 'Sewing',
        'priceMinor': 4500000,
        'currency': 'NGN',
        'requiresMaterialPickup': true,
        'completionDate': '2026-12-25',
        'nextActions': ['FittingQC', 'Cancelled'],
        'events': const [],
        'exceptions': {
          'originalCompletionDate': '2026-12-20',
          'extension': {
            'previousDate': '2026-12-20',
            'requestedDate': '2026-12-25',
            'reason': 'Extra embroidery time needed',
            'requestedAtUtc': '2026-12-18T09:00:00Z',
            'status': 'Accepted',
            'answeredAtUtc': '2026-12-18T11:00:00Z',
          },
          'canRequestExtension': false,
          'lateSinceUtc': '2026-12-26T00:00:00Z',
          'remakesUsed': 1,
          'remakesLeft': 1,
          'remakeAllowedUntilUtc': '2026-12-30T12:00:00Z',
          'cancelledForLateTailor': false,
        },
      });

      final ex = timeline.exceptions!;
      expect(ex.originalCompletionDate, DateTime(2026, 12, 20));
      expect(ex.hasMovedCompletionDate(timeline.completionDate), isTrue);
      expect(ex.extension?.status, ExtensionStatus.accepted);
      expect(ex.extension?.reason, 'Extra embroidery time needed');
      expect(ex.canRequestExtension, isFalse);
      expect(ex.lateSinceUtc, DateTime.utc(2026, 12, 26));
      expect(ex.remakesUsed, 1);
      expect(ex.remakesLeft, 1);
      expect(ex.canRequestRemakeAt(DateTime.utc(2026, 12, 29)), isTrue);
      expect(ex.canRequestRemakeAt(DateTime.utc(2026, 12, 31)), isFalse);
    });

    test('EarningsModels parses TailorDebt with owedMinor and entries', () {
      final debt = EarningsModels.parseTailorDebt({
        'tailorUserId': 'tailor-1',
        'owedMinor': 1500000,
        'currency': 'NGN',
        'entries': [
          {
            'kind': 'TailorCharged',
            'orderId': 'ord-1',
            'amountMinor': 2000000,
            'description': 'Advance repaid after late cancellation',
            'atUtc': '2026-12-15T10:00:00Z',
          },
          {
            'kind': 'DebtRecovered',
            'orderId': 'ord-2',
            'amountMinor': -500000,
            'description': 'Kept from payout',
            'atUtc': '2026-12-16T10:00:00Z',
          },
        ],
      });

      expect(debt.owedMinor, 1500000);
      expect(debt.entries.length, 2);
      expect(debt.entries[0].kind, TailorDebtKind.tailorCharged);
      expect(debt.entries[0].amountMinor, 2000000);
      expect(debt.entries[1].kind, TailorDebtKind.debtRecovered);
      expect(debt.entries[1].amountMinor, -500000);
    });

    test('RiderTrip stop gating and returning-to-tailor helpers', () {
      final deliveryAtCustomer = _riderTrip(
        kind: TripKind.delivery,
        nextHandover: HandoverStage.dropoff,
        stops: [
          _stop(HandoverStage.pickup, HandoverParty.tailor),
          _stop(HandoverStage.dropoff, HandoverParty.customer),
        ],
      );
      expect(deliveryAtCustomer.isAtCustomerStop, isTrue);
      expect(deliveryAtCustomer.isReturningToTailor, isFalse);

      final deliveryReturning = _riderTrip(
        kind: TripKind.delivery,
        nextHandover: HandoverStage.dropoff,
        stops: [
          _stop(HandoverStage.pickup, HandoverParty.tailor),
          _stop(HandoverStage.dropoff, HandoverParty.tailor),
        ],
      );
      expect(deliveryReturning.isAtCustomerStop, isFalse);
      expect(deliveryReturning.isReturningToTailor, isTrue);
      expect(
        handoverPartyRoleName(
          kind: deliveryReturning.kind,
          stage: HandoverStage.dropoff,
          stopParty: HandoverParty.tailor,
        ),
        'tailor',
      );
      expect(
        handoverStageExplanation(
          kind: deliveryReturning.kind,
          stage: HandoverStage.dropoff,
          returningToTailor: true,
        ),
        contains('tailor workshop'),
      );

      final returnAtCustomer = _riderTrip(
        kind: TripKind.returnTrip,
        nextHandover: HandoverStage.pickup,
        stops: [
          _stop(HandoverStage.pickup, HandoverParty.customer),
          _stop(HandoverStage.dropoff, HandoverParty.tailor),
        ],
      );
      expect(returnAtCustomer.isAtCustomerStop, isTrue);

      final deliveryAtTailorPickup = _riderTrip(
        kind: TripKind.delivery,
        nextHandover: HandoverStage.pickup,
        stops: [
          _stop(HandoverStage.pickup, HandoverParty.tailor),
          _stop(HandoverStage.dropoff, HandoverParty.customer),
        ],
      );
      expect(deliveryAtTailorPickup.isAtCustomerStop, isFalse);
    });
  });
}
