import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../state/handover_pin_provider.dart';

/// Customer Profile setting for turning handover codes on/off, for riders and
/// for collecting from the tailor.
class DeliveryCodeSettingPage extends ConsumerStatefulWidget {
  const DeliveryCodeSettingPage({super.key});

  @override
  ConsumerState<DeliveryCodeSettingPage> createState() =>
      _DeliveryCodeSettingPageState();
}

class _DeliveryCodeSettingPageState
    extends ConsumerState<DeliveryCodeSettingPage> {
  Future<void> _onToggle(bool nextValue) async {
    if (!nextValue) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            'Turn off delivery codes?',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            "Riders can hand over, and your tailor can mark an order as collected, without a code. We'll email you to confirm.",
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(false),
              child: const Text('Keep codes on'),
            ),
            FilledButton(
              key: const Key('confirm_disable_delivery_code_button'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.oxblood,
                foregroundColor: AppColors.champagne,
              ),
              onPressed: () => Navigator.of(ctx).pop(true),
              child: const Text('Turn off'),
            ),
          ],
        ),
      );
      if (confirmed != true || !mounted) return;
    }

    try {
      await ref
          .read(handoverPinControllerProvider.notifier)
          .setRequirePin(nextValue);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            nextValue
                ? 'Delivery codes turned on.'
                : 'Delivery codes turned off.',
          ),
        ),
      );
    } on ConflictFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(handoverPinControllerProvider);
    final controller = ref.read(handoverPinControllerProvider.notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('Delivery code')),
      body: LoadingOverlay(
        isLoading: state.isSaving,
        message: 'Updating delivery code setting...',
        child: _buildBody(state, controller),
      ),
    );
  }

  Widget _buildBody(
    HandoverPinState state,
    HandoverPinController controller,
  ) {
    if (state.error != null && state.setting == null) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && state.setting == null) {
      return const RingTLoadingView(
          message: 'Loading delivery code setting...');
    }

    final requirePin = state.requirePin;

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(16),
        children: [
          Card(
            margin: EdgeInsets.zero,
            child: SwitchListTile(
              key: const Key('delivery_code_switch'),
              contentPadding: const EdgeInsets.symmetric(
                horizontal: 16,
                vertical: 8,
              ),
              activeThumbColor: AppColors.oxblood,
              title: Text(
                'Require delivery code',
                style: AppTextStyles.heading(fontSize: 17),
              ),
              subtitle: Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  requirePin
                      ? 'Riders must enter your 4-digit code to collect your fabric or hand over your garment. Your tailor must enter it when you collect in person.'
                      : 'Delivery codes are off for your handovers. Turn this back on at any time for added protection.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
              ),
              value: requirePin,
              onChanged: state.isSaving ? null : _onToggle,
            ),
          ),
          const SizedBox(height: 14),
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: AppColors.champagne.withValues(alpha: 0.22),
              borderRadius: BorderRadius.circular(14),
              border: Border.all(
                color: AppColors.gold.withValues(alpha: 0.45),
              ),
            ),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(
                  Icons.verified_user_outlined,
                  size: 20,
                  color: AppColors.oxblood,
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: Text(
                    "Your tailor's handovers with riders always need a code, even if you turn delivery codes off for your own handovers.",
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.ink,
                    ),
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
