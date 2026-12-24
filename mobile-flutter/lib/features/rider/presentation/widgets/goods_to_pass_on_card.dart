import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/rider_entities.dart';
import '../state/rider_profile_provider.dart';

/// Tells a rider whose trip moved to someone else that the goods are still
/// theirs to look after, with the code to read out when handing them over.
class GoodsToPassOnCard extends ConsumerWidget {
  final GoodsToPassOn goods;

  const GoodsToPassOnCard({super.key, required this.goods});

  Future<void> _call(BuildContext context, WidgetRef ref, String phone) async {
    try {
      await ref.read(riderExternalLauncherProvider).callPhone(phone);
    } on AppFailure catch (failure) {
      if (!context.mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final name = goods.nextRiderName?.trim() ?? '';
    final phone = goods.nextRiderPhone?.trim() ?? '';
    final muted = AppTextStyles.body(fontSize: 13, color: AppColors.ivory);

    return Container(
      key: Key('goods_to_pass_on_${goods.tripId}'),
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
            riderTripKindLabel(goods.kind),
            style: AppTextStyles.label(
              fontSize: 12,
              color: AppColors.champagne,
            ),
          ),
          const SizedBox(height: 4),
          Text(
            name.isEmpty
                ? 'Keep these goods safe for the next rider'
                : 'Hand these goods to $name',
            style: AppTextStyles.heading(fontSize: 19, color: AppColors.ivory),
          ),
          const SizedBox(height: 6),
          Text(
            name.isEmpty
                ? 'We are finding another rider for this trip. You are responsible for the goods until they enter your code.'
                : 'You are responsible for the goods until $name enters this code. Read it out only when they are in front of you.',
            style: muted,
          ),
          if (name.isNotEmpty) ...[
            const SizedBox(height: 10),
            Text(
              'Your code: ${goods.code}',
              style: AppTextStyles.heading(
                fontSize: 22,
                color: AppColors.champagne,
              ),
            ),
          ],
          if (phone.isNotEmpty) ...[
            const SizedBox(height: 12),
            OutlinedButton.icon(
              key: Key('goods_to_pass_on_call_${goods.tripId}'),
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.champagne,
                side: const BorderSide(color: AppColors.champagne),
              ),
              onPressed: () => _call(context, ref, phone),
              icon: const Icon(Icons.phone_outlined, size: 18),
              label: Text(name.isEmpty ? 'Call the next rider' : 'Call $name'),
            ),
          ],
        ],
      ),
    );
  }
}
