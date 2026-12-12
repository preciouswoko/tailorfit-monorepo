import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import 'live_tracking_map.dart';

/// Displays active and completed delivery trips for a customer order,
/// including stage text, rider vehicle type, live map (or fallback), ETA,
/// staleness badge, customer handover code (or PIN-off notice), and
/// short-lived handover photos (loaded directly, never cached to disk).
class LiveTrackingSection extends StatelessWidget {
  final CustomerOrderDetail detail;
  final OrderTracking tracking;

  const LiveTrackingSection({
    super.key,
    required this.detail,
    required this.tracking,
  });

  static String stageLabelForCustomer(TripTracking trip) {
    final isFabricRun = trip.kind == TripKind.materialPickup;
    return switch (trip.stage) {
      TripStage.findingRider => 'Finding a rider',
      TripStage.headingToPickup =>
        isFabricRun ? 'Rider heading to you' : 'Rider heading to your tailor',
      TripStage.headingToDropoff => isFabricRun
          ? 'Rider bringing it to your tailor'
          : 'Rider bringing it to you',
      TripStage.handedOver => 'Handed over',
      TripStage.completed => 'Completed',
      TripStage.cancelled => 'Cancelled',
    };
  }

  static String formatEta(TripEta eta, {DateTime? nowUtc}) {
    final reference = (nowUtc ?? DateTime.now()).toUtc();
    final diffSeconds =
        eta.arrivesAtUtc.toUtc().difference(reference).inSeconds;
    final minutes = diffSeconds > 0
        ? (diffSeconds / 60).ceil().clamp(1, 999)
        : eta.durationSeconds > 0
            ? (eta.durationSeconds / 60).ceil().clamp(1, 999)
            : 1;
    final km = (eta.distanceMeters / 1000).toStringAsFixed(1);
    final isEstimate = eta.source.toLowerCase() == 'estimate';
    final base = 'Arrives in about $minutes min ($km km)';
    return isEstimate ? '$base, estimated' : base;
  }

  @override
  Widget build(BuildContext context) {
    if (tracking.trips.isEmpty) {
      return const SizedBox.shrink();
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        for (var i = 0; i < tracking.trips.length; i++) ...[
          if (i > 0) const SizedBox(height: 12),
          if (tracking.trips[i].isActive)
            _ActiveTripCard(
              detail: detail,
              trip: tracking.trips[i],
              customerPinRequired: tracking.customerPinRequired,
            )
          else
            _FinishedTripRow(trip: tracking.trips[i]),
        ],
      ],
    );
  }
}

class _ActiveTripCard extends StatelessWidget {
  final CustomerOrderDetail detail;
  final TripTracking trip;
  final bool customerPinRequired;

  const _ActiveTripCard({
    required this.detail,
    required this.trip,
    required this.customerPinRequired,
  });

  @override
  Widget build(BuildContext context) {
    final stageText = LiveTrackingSection.stageLabelForCustomer(trip);
    final etaText =
        trip.eta != null ? LiveTrackingSection.formatEta(trip.eta!) : null;
    final riderLoc = trip.riderLocation;
    final isStale = riderLoc?.isStale == true;
    final freshnessText =
        isStale ? 'Last seen ${riderLoc!.ageSeconds}s ago' : null;
    final vehicle = trip.riderVehicleType?.trim();

    final address = trip.kind == TripKind.materialPickup
        ? (detail.materialPickupAddress ?? detail.deliveryAddress)
        : detail.deliveryAddress;
    final customerPinTitle = trip.kind == TripKind.materialPickup
        ? 'Fabric pickup'
        : 'Delivery address';

    final photos = trip.handovers
        .where((h) => h.photoUrl != null && h.photoUrl!.trim().isNotEmpty)
        .toList();

    return Card(
      key: Key('active_trip_card_${trip.tripId}'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.local_shipping_outlined,
                  size: 20,
                  color: AppColors.oxblood,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    trip.kind.label,
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
                if (vehicle != null && vehicle.isNotEmpty)
                  Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 10,
                      vertical: 4,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.3),
                      borderRadius: BorderRadius.circular(16),
                    ),
                    child: Text(
                      vehicle,
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.oxblood,
                      ),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            Text(
              stageText,
              key: Key('trip_stage_text_${trip.tripId}'),
              style: AppTextStyles.label(fontSize: 14.5, color: AppColors.ink),
            ),
            if (etaText != null) ...[
              const SizedBox(height: 4),
              Text(
                etaText,
                key: Key('trip_eta_text_${trip.tripId}'),
                style: AppTextStyles.body(
                  fontSize: 13.5,
                  color: AppColors.oxblood,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ],
            if (freshnessText != null) ...[
              const SizedBox(height: 4),
              Row(
                children: [
                  const Icon(
                    Icons.history_toggle_off,
                    size: 15,
                    color: AppColors.muted,
                  ),
                  const SizedBox(width: 4),
                  Text(
                    freshnessText,
                    key: Key('trip_stale_text_${trip.tripId}'),
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: AppColors.muted,
                    ),
                  ),
                ],
              ),
            ],
            if (trip.stage != TripStage.findingRider) ...[
              const SizedBox(height: 12),
              LiveTrackingMap(
                tripId: trip.tripId,
                riderLocation: riderLoc,
                customerLatitude: address?.latitude,
                customerLongitude: address?.longitude,
                customerPinTitle: customerPinTitle,
                stageText: stageText,
                etaText: etaText,
                freshnessText: freshnessText,
              ),
            ],
            if (!customerPinRequired) ...[
              const SizedBox(height: 12),
              _PinOffBanner(tripId: trip.tripId),
            ] else if (trip.shouldShowCustomerHandoverCode) ...[
              const SizedBox(height: 12),
              _CustomerHandoverCodeCard(
                tripId: trip.tripId,
                code: trip.handoverCode!.trim(),
              ),
            ],
            if (photos.isNotEmpty) ...[
              const SizedBox(height: 12),
              _HandoverPhotosStrip(handovers: photos),
            ],
          ],
        ),
      ),
    );
  }
}

class _FinishedTripRow extends StatelessWidget {
  final TripTracking trip;

  const _FinishedTripRow({required this.trip});

  @override
  Widget build(BuildContext context) {
    final stageText = LiveTrackingSection.stageLabelForCustomer(trip);
    final vehicle = trip.riderVehicleType?.trim();
    final photos = trip.handovers
        .where((h) => h.photoUrl != null && h.photoUrl!.trim().isNotEmpty)
        .toList();

    return Card(
      key: Key('finished_trip_row_${trip.tripId}'),
      margin: EdgeInsets.zero,
      child: ExpansionTile(
        tilePadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
        childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 14),
        leading: Icon(
          trip.stage == TripStage.cancelled
              ? Icons.cancel_outlined
              : Icons.check_circle_outline,
          color: trip.stage == TripStage.cancelled
              ? AppColors.error
              : AppColors.success,
        ),
        title: Text(
          trip.kind.label,
          style: AppTextStyles.label(fontSize: 15, color: AppColors.ink),
        ),
        subtitle: Text(
          vehicle != null && vehicle.isNotEmpty
              ? '$stageText · $vehicle'
              : stageText,
          style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
        ),
        children: [
          if (trip.completedAtUtc != null)
            Align(
              alignment: Alignment.centerLeft,
              child: Text(
                'Finished on ${_formatDateTime(trip.completedAtUtc!.toLocal())}',
                style:
                    AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
              ),
            ),
          if (photos.isNotEmpty) ...[
            const SizedBox(height: 10),
            _HandoverPhotosStrip(handovers: photos),
          ],
        ],
      ),
    );
  }
}

class _CustomerHandoverCodeCard extends StatelessWidget {
  final String tripId;
  final String code;

  const _CustomerHandoverCodeCard({
    required this.tripId,
    required this.code,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      key: Key('customer_handover_code_card_$tripId'),
      width: double.infinity,
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(14),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'Your code for the rider: $code',
            style: AppTextStyles.heading(
              fontSize: 20,
              color: AppColors.champagne,
            ),
          ),
          const SizedBox(height: 6),
          Text(
            'Read it out in person only. Never share it by message or phone.',
            style: AppTextStyles.body(
              fontSize: 13,
              color: AppColors.ivory,
            ),
          ),
        ],
      ),
    );
  }
}

class _PinOffBanner extends StatelessWidget {
  final String tripId;

  const _PinOffBanner({required this.tripId});

  @override
  Widget build(BuildContext context) {
    return Container(
      key: Key('customer_pin_off_banner_$tripId'),
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.22),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.45)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'No code needed. You turned delivery codes off.',
            style: AppTextStyles.body(
              fontSize: 13.5,
              color: AppColors.ink,
              fontWeight: FontWeight.w500,
            ),
          ),
          const SizedBox(height: 6),
          TextButton(
            key: Key('pin_off_settings_link_$tripId'),
            style: TextButton.styleFrom(
              padding: EdgeInsets.zero,
              minimumSize: const Size(0, 32),
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            ),
            onPressed: () => context.push('/customer/delivery-code'),
            child: const Text('Delivery code settings'),
          ),
        ],
      ),
    );
  }
}

class _HandoverPhotosStrip extends StatelessWidget {
  final List<TripHandover> handovers;

  const _HandoverPhotosStrip({required this.handovers});

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          'Handover photos',
          style: AppTextStyles.label(fontSize: 13, color: AppColors.muted),
        ),
        const SizedBox(height: 8),
        SizedBox(
          height: 88,
          child: ListView.separated(
            scrollDirection: Axis.horizontal,
            itemCount: handovers.length,
            separatorBuilder: (_, __) => const SizedBox(width: 8),
            itemBuilder: (context, index) {
              final handover = handovers[index];
              final url = handover.photoUrl!.trim();
              return ClipRRect(
                borderRadius: BorderRadius.circular(10),
                child: Image.network(
                  url,
                  width: 88,
                  height: 88,
                  fit: BoxFit.cover,
                  cacheWidth: 176,
                  errorBuilder: (_, __, ___) => Container(
                    width: 88,
                    height: 88,
                    color: AppColors.ivory,
                    alignment: Alignment.center,
                    child: const Icon(
                      Icons.image_not_supported_outlined,
                      color: AppColors.muted,
                    ),
                  ),
                ),
              );
            },
          ),
        ),
      ],
    );
  }
}

String _formatDateTime(DateTime date) {
  const months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${date.day} ${months[date.month - 1]} ${date.year}, $hh:$mm';
}
