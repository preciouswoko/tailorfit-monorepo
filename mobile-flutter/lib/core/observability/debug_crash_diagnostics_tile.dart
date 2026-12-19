import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../shared/themes/app_colors.dart';
import '../../shared/themes/app_text_styles.dart';
import 'observability_providers.dart';

/// Hidden diagnostics version label available only in debug and profile builds
/// (`!kReleaseMode`). Long-pressing offers a "Send test crash" action so
/// Crashlytics reporting can be verified without touching release builds or
/// `profile_security_section.dart`.
class DebugCrashDiagnosticsTile extends ConsumerWidget {
  final String versionLabel;

  const DebugCrashDiagnosticsTile({
    super.key,
    this.versionLabel = 'TailorFit v1.1.0',
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (kReleaseMode) return const SizedBox.shrink();

    const modeLabel = kProfileMode ? 'profile' : 'debug';
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Center(
        child: GestureDetector(
          key: const Key('debug_crash_diagnostics_trigger'),
          onLongPress: () => _confirmTestCrash(context, ref),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            child: Text(
              '$versionLabel ($modeLabel) · long-press for diagnostics',
              style: AppTextStyles.body(
                fontSize: 12,
                color: AppColors.muted,
              ),
            ),
          ),
        ),
      ),
    );
  }

  Future<void> _confirmTestCrash(BuildContext context, WidgetRef ref) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Diagnostics'),
        content: const Text(
          'Trigger a test crash to verify Firebase Crashlytics delivery? '
          'The app will close immediately.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            key: const Key('send_test_crash_button'),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Send test crash'),
          ),
        ],
      ),
    );
    if (confirmed == true) {
      ref.read(crashReporterProvider).triggerTestCrash();
    }
  }
}
