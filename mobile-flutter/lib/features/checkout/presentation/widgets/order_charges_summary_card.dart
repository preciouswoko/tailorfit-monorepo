import 'package:flutter/material.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/checkout_entities.dart';

/// Displays checkout or frozen order charges, refundable delivery buffer,
/// per-trip breakdown (including free trips), and tax-inclusive VAT note.
class OrderChargesSummaryCard extends StatelessWidget {
  final OrderCharges charges;
  final FreeTripsBalance? freeTrips;
  final String title;

  const OrderChargesSummaryCard({
    super.key,
    required this.charges,
    this.freeTrips,
    this.title = 'Price summary',
  });

  @override
  Widget build(BuildContext context) {
    final delivery = charges.delivery;

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: AppTextStyles.heading(fontSize: 18)),
            if (freeTrips != null && freeTrips!.totalLeft > 0) ...[
              const SizedBox(height: 10),
              Container(
                key: const Key('free_trips_banner'),
                width: double.infinity,
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 8,
                ),
                decoration: BoxDecoration(
                  color: AppColors.success.withValues(alpha: 0.1),
                  borderRadius: BorderRadius.circular(10),
                  border: Border.all(
                    color: AppColors.success.withValues(alpha: 0.35),
                  ),
                ),
                child: Row(
                  children: [
                    const Icon(
                      Icons.local_offer_outlined,
                      size: 16,
                      color: AppColors.success,
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        'You have ${freeTrips!.totalLeft} free trips. Applied automatically, fabric run first.',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.success,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
            const SizedBox(height: 12),
            for (final line in charges.lines) ...[
              _ChargeRow(
                label: line.kind == OrderChargeLineKind.discount &&
                        charges.voucherCode != null
                    ? 'Voucher ${charges.voucherCode}'
                    : line.kind.displayLabel,
                amountText: CurrencyFormatter.formatNaira(line.amountMinor),
                color: line.kind == OrderChargeLineKind.discount
                    ? AppColors.success
                    : AppColors.ink,
              ),
              if (line.kind == OrderChargeLineKind.deliveryExtras &&
                  delivery?.extrasPolicy != null &&
                  delivery!.extrasPolicy!.trim().isNotEmpty) ...[
                Padding(
                  padding: const EdgeInsets.only(top: 2, bottom: 8),
                  child: Text(
                    delivery.extrasPolicy!.trim(),
                    style: AppTextStyles.body(
                      fontSize: 12,
                      color: AppColors.muted,
                    ),
                  ),
                ),
              ] else
                const SizedBox(height: 8),
            ],
            if (delivery != null && delivery.trips.isNotEmpty) ...[
              const Divider(height: 20),
              Text(
                'Delivery trips',
                style: AppTextStyles.label(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
              const SizedBox(height: 8),
              for (final trip in delivery.trips) ...[
                _TripRow(trip: trip),
                const SizedBox(height: 6),
              ],
            ],
            const Divider(height: 20),
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Total',
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
                Text(
                  CurrencyFormatter.formatNaira(charges.totalMinor),
                  key: const Key('charges_total_amount'),
                  style: AppTextStyles.heading(
                    fontSize: 19,
                    color: AppColors.oxblood,
                  ),
                ),
              ],
            ),
            if (charges.taxMinor > 0) ...[
              const SizedBox(height: 4),
              Text(
                'Includes ${charges.taxLabel} ${CurrencyFormatter.formatNaira(charges.taxMinor)}',
                key: const Key('charges_tax_note'),
                style: AppTextStyles.body(
                  fontSize: 12,
                  color: AppColors.muted,
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _ChargeRow extends StatelessWidget {
  final String label;
  final String amountText;
  final Color color;

  const _ChargeRow({
    required this.label,
    required this.amountText,
    required this.color,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: Text(
            label,
            style: AppTextStyles.body(fontSize: 14, color: color),
          ),
        ),
        const SizedBox(width: 12),
        Text(
          amountText,
          style: AppTextStyles.body(
            fontSize: 14,
            fontWeight: FontWeight.w600,
            color: color,
          ),
        ),
      ],
    );
  }
}

class _TripRow extends StatelessWidget {
  final OrderDeliveryTrip trip;

  const _TripRow({required this.trip});

  @override
  Widget build(BuildContext context) {
    final isFree = trip.freeTrip != null;
    final priceText = isFree
        ? 'Free (${trip.freeTrip!.label})'
        : CurrencyFormatter.formatNaira(trip.totalMinor);

    return Row(
      children: [
        const Icon(
          Icons.two_wheeler_outlined,
          size: 15,
          color: AppColors.muted,
        ),
        const SizedBox(width: 6),
        Expanded(
          child: Text(
            '${trip.kind.label} • ${trip.distanceKmLabel}',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
          ),
        ),
        Text(
          priceText,
          style: AppTextStyles.label(
            fontSize: 13,
            color: isFree ? AppColors.success : AppColors.ink,
          ),
        ),
      ],
    );
  }
}
