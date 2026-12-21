import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/security/app_lock_controller.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import 'error_banner.dart';
import 'tailorfit_button.dart';

/// Full-screen biometric lock overlay shown when fingerprint lock is enabled
/// after inactivity, backgrounding, or cold restart.
class AppLockScreen extends ConsumerStatefulWidget {
  final VoidCallback onUsePassword;

  const AppLockScreen({
    super.key,
    required this.onUsePassword,
  });

  @override
  ConsumerState<AppLockScreen> createState() => _AppLockScreenState();
}

class _AppLockScreenState extends ConsumerState<AppLockScreen> {
  bool _autoPrompted = false;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || _autoPrompted) return;
      _autoPrompted = true;
      ref.read(appLockControllerProvider.notifier).unlockWithBiometrics();
    });
  }

  @override
  Widget build(BuildContext context) {
    final lockState = ref.watch(appLockControllerProvider);

    return Scaffold(
      backgroundColor: AppColors.oxbloodDeep,
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(28),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 380),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Container(
                    width: 84,
                    height: 84,
                    decoration: BoxDecoration(
                      shape: BoxShape.circle,
                      color: AppColors.oxblood,
                      border: Border.all(
                        color: AppColors.champagne.withValues(alpha: 0.7),
                        width: 1.5,
                      ),
                    ),
                    child: const Icon(
                      Icons.fingerprint_rounded,
                      size: 46,
                      color: AppColors.champagne,
                    ),
                  ),
                  const SizedBox(height: 22),
                  Text(
                    'TailorFit Locked',
                    textAlign: TextAlign.center,
                    style: AppTextStyles.display(
                      fontSize: 26,
                      color: AppColors.ivory,
                    ),
                  ),
                  const SizedBox(height: 10),
                  Text(
                    lockState.lockReason ??
                        'Verify your fingerprint or device biometrics to continue.',
                    textAlign: TextAlign.center,
                    style: AppTextStyles.body(
                      fontSize: 14,
                      color: AppColors.champagne.withValues(alpha: 0.9),
                    ),
                  ),
                  if (lockState.errorMessage != null) ...[
                    const SizedBox(height: 18),
                    ErrorBanner(message: lockState.errorMessage!),
                  ],
                  const SizedBox(height: 28),
                  SizedBox(
                    width: double.infinity,
                    child: ElevatedButton.icon(
                      key: const Key('app_lock_unlock_button'),
                      onPressed: lockState.isAuthenticating
                          ? null
                          : () => ref
                              .read(appLockControllerProvider.notifier)
                              .unlockWithBiometrics(),
                      style: ElevatedButton.styleFrom(
                        backgroundColor: AppColors.champagne,
                        foregroundColor: AppColors.oxbloodDeep,
                        padding: const EdgeInsets.symmetric(
                          horizontal: 20,
                          vertical: 15,
                        ),
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(14),
                        ),
                      ),
                      icon: const Icon(Icons.fingerprint_rounded),
                      label: Text(
                        lockState.isAuthenticating
                            ? 'Waiting for fingerprint…'
                            : 'Unlock with Fingerprint',
                        style: AppTextStyles.body(
                          fontSize: 15,
                          fontWeight: FontWeight.w700,
                          color: AppColors.oxbloodDeep,
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 14),
                  TextButton(
                    key: const Key('app_lock_password_fallback_button'),
                    onPressed: lockState.isAuthenticating
                        ? null
                        : widget.onUsePassword,
                    child: Text(
                      'Sign in with password instead',
                      style: AppTextStyles.label(
                        color: AppColors.champagne,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Bottom sheet allowing the user to toggle Fingerprint / Biometric unlock
/// and choose their preferred inactivity session timeout.
class AppLockSettingsSheet extends ConsumerStatefulWidget {
  const AppLockSettingsSheet({super.key});

  static Future<void> show(BuildContext context) {
    return showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => const AppLockSettingsSheet(),
    );
  }

  @override
  ConsumerState<AppLockSettingsSheet> createState() =>
      _AppLockSettingsSheetState();
}

class _AppLockSettingsSheetState extends ConsumerState<AppLockSettingsSheet> {
  @override
  void initState() {
    super.initState();
    Future.microtask(
      () => ref.read(appLockControllerProvider.notifier).initialize(),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lockState = ref.watch(appLockControllerProvider);
    final notifier = ref.read(appLockControllerProvider.notifier);

    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 20, 20, 24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Fingerprint & Session Timeout',
                    style: AppTextStyles.heading(fontSize: 20),
                  ),
                ),
                IconButton(
                  icon: const Icon(Icons.close),
                  onPressed: () => Navigator.of(context).pop(),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              'Protect your account with fingerprint / biometric unlock and automatic inactivity timeouts.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 16),
            Card(
              margin: EdgeInsets.zero,
              child: SwitchListTile(
                key: const Key('biometric_lock_switch'),
                value: lockState.biometricEnabled,
                activeThumbColor: AppColors.oxblood,
                secondary: const Icon(
                  Icons.fingerprint_rounded,
                  color: AppColors.oxblood,
                ),
                title: Text(
                  'Fingerprint / Biometric Unlock',
                  style: AppTextStyles.body(fontWeight: FontWeight.w600),
                ),
                subtitle: Text(
                  lockState.biometricSupported
                      ? 'Require fingerprint or device lock when reopening TailorFit or after inactivity.'
                      : 'Enroll a fingerprint or screen lock in your phone settings to enable this.',
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
                onChanged: lockState.isAuthenticating
                    ? null
                    : (val) => notifier.setBiometricEnabled(val),
              ),
            ),
            if (lockState.errorMessage != null) ...[
              const SizedBox(height: 12),
              ErrorBanner(message: lockState.errorMessage!),
            ],
            const SizedBox(height: 18),
            Text(
              'Inactivity timeout',
              style: AppTextStyles.label(fontSize: 13, color: AppColors.ink),
            ),
            const SizedBox(height: 4),
            Text(
              lockState.biometricEnabled
                  ? 'TailorFit locks automatically after this much idle time.'
                  : 'TailorFit signs you out automatically after this much idle time.',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            const SizedBox(height: 10),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final minutes in AppLockState.timeoutOptionsMinutes)
                  ChoiceChip(
                    key: Key('inactivity_timeout_$minutes'),
                    label: Text(
                      minutes == 0
                          ? 'Off'
                          : (minutes == 60 ? '1 hour' : '$minutes min'),
                    ),
                    selected: lockState.inactivityTimeoutMinutes == minutes,
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    labelStyle: AppTextStyles.label(
                      fontSize: 12.5,
                      color: lockState.inactivityTimeoutMinutes == minutes
                          ? AppColors.champagne
                          : AppColors.ink,
                    ),
                    onSelected: (_) =>
                        notifier.setInactivityTimeoutMinutes(minutes),
                  ),
              ],
            ),
            const SizedBox(height: 22),
            TailorFitPrimaryButton(
              label: 'Done',
              onPressed: () => Navigator.of(context).pop(),
            ),
          ],
        ),
      ),
    );
  }
}
