import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/security_entities.dart';
import '../state/security_provider.dart';

class DevicesPage extends ConsumerStatefulWidget {
  const DevicesPage({super.key});

  @override
  ConsumerState<DevicesPage> createState() => _DevicesPageState();
}

class _DevicesPageState extends ConsumerState<DevicesPage> {
  String? _removingId;
  String? _actionError;

  Future<void> _confirmSignOutDevice(KnownDevice device) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Sign out device?'),
        content: Text(
          'End sessions on "${device.label}"? That device will need an emailed verification code the next time it signs in.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(
              'Sign Out',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          ),
        ],
      ),
    );
    if (confirmed != true) return;

    setState(() {
      _removingId = device.id;
      _actionError = null;
    });
    try {
      await ref.read(securityRepositoryProvider).removeDevice(device.id);
      ref.invalidate(knownDevicesProvider);
    } on AppFailure catch (f) {
      if (mounted) setState(() => _actionError = f.message);
    } finally {
      if (mounted) setState(() => _removingId = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final devicesAsync = ref.watch(knownDevicesProvider);
    final currentDeviceId = ref.watch(currentDeviceIdProvider).valueOrNull;

    return Scaffold(
      appBar: AppBar(title: const Text('Signed-In Devices')),
      body: devicesAsync.when(
        loading: () => const RingTLoadingView(message: 'Loading devices...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(knownDevicesProvider),
        ),
        data: (devices) {
          return RefreshIndicator(
            color: AppColors.oxblood,
            onRefresh: () async {
              ref.invalidate(knownDevicesProvider);
              await ref.read(knownDevicesProvider.future);
            },
            child: ListView(
              padding: const EdgeInsets.all(20),
              children: [
                Text(
                  'Devices on your account',
                  style: AppTextStyles.heading(fontSize: 22),
                ),
                const SizedBox(height: 6),
                Text(
                  'Sign out any device you do not recognize. Removed devices must verify with a 6-digit email code to sign in again.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
                if (_actionError != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: _actionError!),
                ],
                const SizedBox(height: 16),
                if (devices.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Text(
                        'No devices recorded yet.',
                        style: AppTextStyles.body(color: AppColors.muted),
                        textAlign: TextAlign.center,
                      ),
                    ),
                  )
                else
                  for (final device in devices)
                    _DeviceCard(
                      device: device,
                      isThisDevice: currentDeviceId != null &&
                          device.id == currentDeviceId,
                      isRemoving: _removingId == device.id,
                      onSignOut: () => _confirmSignOutDevice(device),
                    ),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _DeviceCard extends StatelessWidget {
  final KnownDevice device;
  final bool isThisDevice;
  final bool isRemoving;
  final VoidCallback onSignOut;

  const _DeviceCard({
    required this.device,
    required this.isThisDevice,
    required this.isRemoving,
    required this.onSignOut,
  });

  @override
  Widget build(BuildContext context) {
    final locationParts = [
      if (device.lastCountry != null && device.lastCountry!.isNotEmpty)
        device.lastCountry!,
      if (device.lastIpAddress != null && device.lastIpAddress!.isNotEmpty)
        device.lastIpAddress!,
    ];

    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(Icons.smartphone_outlined, color: AppColors.oxblood),
                const SizedBox(width: 10),
                Expanded(
                  child: Text(
                    device.label,
                    style: AppTextStyles.body(
                      fontSize: 15,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                if (isThisDevice)
                  Container(
                    padding:
                        const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: AppColors.oxblood,
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Text(
                      'This device',
                      style: AppTextStyles.label(
                        fontSize: 11,
                        color: AppColors.champagne,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            Text(
              'Last active: ${_formatUtc(device.lastSeenAtUtc)}',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            if (locationParts.isNotEmpty) ...[
              const SizedBox(height: 2),
              Text(
                locationParts.join(' • '),
                style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
              ),
            ],
            if (!isThisDevice) ...[
              const SizedBox(height: 10),
              Align(
                alignment: Alignment.centerRight,
                child: TextButton.icon(
                  onPressed: isRemoving ? null : onSignOut,
                  icon: isRemoving
                      ? const RingTLoader(size: 16, darkSurface: false)
                      : const Icon(
                          Icons.logout,
                          size: 18,
                          color: AppColors.error,
                        ),
                  label: Text(
                    'Sign out device',
                    style: AppTextStyles.label(color: AppColors.error),
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }

  static String _formatUtc(DateTime dt) {
    final local = dt.toLocal();
    final m = local.month.toString().padLeft(2, '0');
    final d = local.day.toString().padLeft(2, '0');
    final h = local.hour.toString().padLeft(2, '0');
    final min = local.minute.toString().padLeft(2, '0');
    return '${local.year}-$m-$d $h:$min';
  }
}
