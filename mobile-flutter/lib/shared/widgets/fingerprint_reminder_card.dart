import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/security/app_lock_controller.dart';
import '../../core/security/fingerprint_reminder_controller.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';

/// Small home-screen card suggesting fingerprint unlock. Takes no space when
/// there is nothing to suggest.
class FingerprintReminderCard extends ConsumerWidget {
  final EdgeInsetsGeometry padding;

  const FingerprintReminderCard({super.key, this.padding = EdgeInsets.zero});

  Future<void> _turnOn(BuildContext context, WidgetRef ref) async {
    final messenger = ScaffoldMessenger.of(context);
    final turnedOn = await ref
        .read(appLockControllerProvider.notifier)
        .setBiometricEnabled(true);
    messenger.showSnackBar(
      SnackBar(
        content: Text(
          turnedOn
              ? 'Fingerprint unlock is on. You can change it in Profile.'
              : 'Fingerprint unlock is still off. You can try again any time.',
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final visible = ref.watch(fingerprintReminderProvider).valueOrNull ?? false;
    if (!visible) return const SizedBox.shrink();

    final isAuthenticating = ref.watch(
      appLockControllerProvider.select((lock) => lock.isAuthenticating),
    );
    final brightness = Theme.of(context).brightness;
    final accent =
        brightness == Brightness.dark ? AppColors.champagne : AppColors.oxblood;

    return Padding(
      padding: padding,
      child: Card(
        key: const Key('fingerprint_reminder_card'),
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(14, 14, 14, 6),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(Icons.fingerprint_rounded, size: 30, color: accent),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Unlock with your fingerprint',
                      style: AppTextStyles.label(fontSize: 15),
                    ),
                    const SizedBox(height: 3),
                    Text(
                      'Come back to TailorFit without typing your password, '
                      'and keep your account private.',
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.mutedOn(brightness),
                      ),
                    ),
                    Wrap(
                      spacing: 8,
                      children: [
                        TextButton(
                          key: const Key('fingerprint_reminder_turn_on'),
                          style: TextButton.styleFrom(
                            foregroundColor: accent,
                            padding: EdgeInsets.zero,
                            alignment: Alignment.centerLeft,
                          ),
                          onPressed: isAuthenticating
                              ? null
                              : () => _turnOn(context, ref),
                          child: const Text('Turn on'),
                        ),
                        TextButton(
                          key: const Key('fingerprint_reminder_not_now'),
                          style: TextButton.styleFrom(
                            foregroundColor: AppColors.mutedOn(brightness),
                          ),
                          onPressed: isAuthenticating
                              ? null
                              : () => ref
                                  .read(fingerprintReminderProvider.notifier)
                                  .dismiss(),
                          child: const Text('Not now'),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
