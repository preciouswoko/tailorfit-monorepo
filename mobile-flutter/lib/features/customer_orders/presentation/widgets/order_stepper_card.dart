import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../domain/services/customer_order_stepper.dart';

/// Displays the customer progress stepper and any exception banner
/// (`Cancelled`, `Disputed`, `Rework`) above it.
class OrderStepperCard extends StatelessWidget {
  final CustomerOrderDetail detail;

  const OrderStepperCard({
    super.key,
    required this.detail,
  });

  @override
  Widget build(BuildContext context) {
    final model = buildCustomerOrderSteps(detail);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (model.banner != null) ...[
          _OrderExceptionBanner(banner: model.banner!),
          const SizedBox(height: 12),
        ],
        Card(
          key: const Key('customer_order_stepper_card'),
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Order progress',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 14),
                for (var i = 0; i < model.steps.length; i++)
                  _StepperRow(
                    step: model.steps[i],
                    isLast: i == model.steps.length - 1,
                  ),
              ],
            ),
          ),
        ),
      ],
    );
  }
}

class _OrderExceptionBanner extends StatelessWidget {
  final CustomerOrderBanner banner;

  const _OrderExceptionBanner({required this.banner});

  @override
  Widget build(BuildContext context) {
    final (icon, fg, bg) = switch (banner.kind) {
      CustomerOrderBannerKind.cancelled => (
          Icons.cancel_outlined,
          AppColors.error,
          AppColors.errorSurface,
        ),
      CustomerOrderBannerKind.disputed => (
          Icons.gavel_outlined,
          AppColors.error,
          AppColors.errorSurface,
        ),
      CustomerOrderBannerKind.rework => (
          Icons.build_outlined,
          AppColors.oxblood,
          AppColors.champagne.withValues(alpha: 0.28),
        ),
    };

    return Container(
      key: Key('order_banner_${banner.kind.name}'),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: fg.withValues(alpha: 0.45)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, size: 20, color: fg),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  banner.title,
                  style: AppTextStyles.label(fontSize: 14, color: fg),
                ),
                if (banner.reason != null && banner.reason!.isNotEmpty) ...[
                  const SizedBox(height: 4),
                  Text(
                    banner.reason!,
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.ink,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _StepperRow extends StatelessWidget {
  final CustomerOrderStep step;
  final bool isLast;

  const _StepperRow({
    required this.step,
    required this.isLast,
  });

  @override
  Widget build(BuildContext context) {
    final isCompleted = step.state == CustomerStepState.completed;
    final isCurrent = step.state == CustomerStepState.current;

    final circleBg = isCompleted
        ? AppColors.oxblood
        : isCurrent
            ? AppColors.champagne.withValues(alpha: 0.35)
            : AppColors.card;
    final circleBorder =
        isCompleted || isCurrent ? AppColors.oxblood : AppColors.border;
    final lineColor = isCompleted ? AppColors.oxblood : AppColors.border;

    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          SizedBox(
            width: 28,
            child: Column(
              children: [
                Container(
                  width: 22,
                  height: 22,
                  decoration: BoxDecoration(
                    color: circleBg,
                    shape: BoxShape.circle,
                    border: Border.all(color: circleBorder, width: 2),
                  ),
                  child: isCompleted
                      ? const Icon(
                          Icons.check,
                          size: 13,
                          color: AppColors.ivory,
                        )
                      : isCurrent
                          ? Center(
                              child: Container(
                                width: 8,
                                height: 8,
                                decoration: const BoxDecoration(
                                  color: AppColors.oxblood,
                                  shape: BoxShape.circle,
                                ),
                              ),
                            )
                          : null,
                ),
                if (!isLast)
                  Expanded(
                    child: Container(
                      width: 2,
                      margin: const EdgeInsets.symmetric(vertical: 2),
                      color: lineColor,
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Padding(
              padding: EdgeInsets.only(bottom: isLast ? 0 : 14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    step.label,
                    style: AppTextStyles.body(
                      fontSize: 14,
                      fontWeight: isCurrent || isCompleted
                          ? FontWeight.w600
                          : FontWeight.w400,
                      color: isCurrent
                          ? AppColors.oxblood
                          : isCompleted
                              ? AppColors.ink
                              : AppColors.muted,
                    ),
                  ),
                  if (step.detail != null && step.detail!.isNotEmpty) ...[
                    const SizedBox(height: 2),
                    Text(
                      step.detail!,
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: isCurrent ? AppColors.gold : AppColors.muted,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}
