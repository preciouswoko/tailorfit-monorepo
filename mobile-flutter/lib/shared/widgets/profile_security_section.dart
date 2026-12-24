import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../core/security/app_lock_controller.dart';
import '../../core/services/notification_preferences_provider.dart';
import '../../features/account/presentation/state/account_provider.dart';
import '../../features/account/presentation/widgets/profile_avatar.dart';
import '../../features/auth/presentation/state/auth_controller.dart';
import '../../features/compliance/domain/entities/due_diligence.dart';
import '../../features/compliance/presentation/state/compliance_provider.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import '../themes/theme_mode_provider.dart';
import 'app_lock_screen.dart';
import 'loading_overlay.dart';
import 'state_views.dart';

/// Shared profile area shown in Customer, Tailor, and Rider shells with due
/// diligence status, next of kin, guarantors, devices, and security alerts.
class ProfileSecuritySection extends ConsumerWidget {
  final Widget? footer;

  const ProfileSecuritySection({super.key, this.footer});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(authControllerProvider).session;
    final profile =
        session != null ? ref.watch(myUserProfileProvider).valueOrNull : null;
    final statusAsync = ref.watch(dueDiligenceStatusProvider);
    final lockState = ref.watch(appLockControllerProvider);
    final themeMode = ref.watch(themeModeProvider);
    final isDarkMode = themeMode == ThemeMode.dark;
    final notifPrefs = ref.watch(notificationPreferencesProvider);

    return statusAsync.when(
      loading: () => const RingTLoadingView(message: 'Loading profile...'),
      error: (err, _) => ErrorStateView(
        error: err,
        onRetry: () => ref.invalidate(dueDiligenceStatusProvider),
      ),
      data: (status) {
        final isRider = status.role.toLowerCase() == 'rider';
        final isCustomer = status.role.toLowerCase() == 'customer';
        final displayName = (profile?.fullName.trim().isNotEmpty ?? false)
            ? profile!.fullName.trim()
            : (session?.email ?? status.role);
        final displayEmail = profile?.email ?? session?.email;

        return RefreshIndicator(
          color: AppColors.oxblood,
          onRefresh: () async {
            ref.invalidate(myUserProfileProvider);
            ref.invalidate(dueDiligenceStatusProvider);
            await ref.read(dueDiligenceStatusProvider.future);
          },
          child: ListView(
            padding: const EdgeInsets.all(20),
            children: [
              Row(
                children: [
                  GestureDetector(
                    key: const Key('profile_header_avatar'),
                    onTap: () => context.push('/profile/edit'),
                    child: ProfileAvatar(
                      photoUrl: profile?.profilePhotoUrl,
                      label: displayName,
                      radius: 30,
                    ),
                  ),
                  const SizedBox(width: 14),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          displayName,
                          style: AppTextStyles.display(fontSize: 22),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                        if (displayEmail != null &&
                            displayEmail.isNotEmpty &&
                            displayEmail != displayName) ...[
                          const SizedBox(height: 2),
                          Text(
                            displayEmail,
                            style: AppTextStyles.body(
                              fontSize: 13,
                              color: AppColors.muted,
                            ),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                        ],
                        const SizedBox(height: 2),
                        Text(
                          '${status.role} account',
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                  ),
                  IconButton(
                    key: const Key('profile_edit_icon_button'),
                    tooltip: 'Edit profile',
                    icon: const Icon(
                      Icons.edit_outlined,
                      color: AppColors.oxblood,
                    ),
                    onPressed: () => context.push('/profile/edit'),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              Card(
                child: ListTile(
                  key: const Key('profile_edit_account_tile'),
                  leading: const Icon(
                    Icons.person_outline,
                    color: AppColors.oxblood,
                  ),
                  title: const Text('Account & Profile'),
                  subtitle: Text(
                    profile?.phoneNumber != null &&
                            profile!.phoneNumber!.isNotEmpty
                        ? '${profile.phoneNumber} · Photo, name & password'
                        : 'Update photo, name, phone number & password',
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => context.push('/profile/edit'),
                ),
              ),
              const SizedBox(height: 16),
              _DueDiligenceCard(status: status),
              if (isRider && !status.canRiderGoOnline) ...[
                const SizedBox(height: 12),
                Container(
                  padding: const EdgeInsets.all(14),
                  decoration: BoxDecoration(
                    color: AppColors.oxblood,
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: Text(
                    'You cannot go online until you submit 2 guarantors and at least one is Verified.',
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.ivory,
                    ),
                  ),
                ),
              ],
              const SizedBox(height: 20),
              Text(
                'Trust & Due Diligence',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: Column(
                  children: [
                    ListTile(
                      leading: const Icon(
                        Icons.contact_emergency_outlined,
                        color: AppColors.oxblood,
                      ),
                      title: const Text('Next of Kin'),
                      subtitle: Text(
                        status.nextOfKin != null
                            ? '${status.nextOfKin!.fullName} (${status.nextOfKin!.relationship})'
                            : 'Not set yet',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => context.push('/profile/next-of-kin'),
                    ),
                    if (!isCustomer) ...[
                      const Divider(height: 1),
                      ListTile(
                        leading: const Icon(
                          Icons.verified_user_outlined,
                          color: AppColors.oxblood,
                        ),
                        title: const Text('Guarantors'),
                        subtitle: Text(
                          '${status.guarantors.length} of ${Guarantor.maxPerUser} submitted',
                        ),
                        trailing: const Icon(Icons.chevron_right),
                        onTap: () => context.push('/profile/guarantors'),
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(height: 20),
              Text(
                'Account Security',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: Column(
                  children: [
                    ListTile(
                      leading: const Icon(
                        Icons.devices_outlined,
                        color: AppColors.oxblood,
                      ),
                      title: const Text('Signed-In Devices'),
                      subtitle: const Text(
                        'Review devices and sign out unfamiliar ones',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => context.push('/profile/devices'),
                    ),
                    const Divider(height: 1),
                    ListTile(
                      leading: const Icon(
                        Icons.shield_outlined,
                        color: AppColors.oxblood,
                      ),
                      title: const Text('Security & Sign-In Alerts'),
                      subtitle: const Text(
                        'Recent sign-ins and emergency sign-out',
                      ),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => context.push('/profile/security'),
                    ),
                    const Divider(height: 1),
                    ListTile(
                      key: const Key('profile_app_lock_tile'),
                      leading: const Icon(
                        Icons.fingerprint_rounded,
                        color: AppColors.oxblood,
                      ),
                      title: const Text('Fingerprint & Session Timeout'),
                      subtitle: Text(lockState.profileSubtitle),
                      trailing: const Icon(Icons.chevron_right),
                      onTap: () => AppLockSettingsSheet.show(context),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 20),
              Text(
                'Notifications',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: Column(
                  children: [
                    SwitchListTile(
                      key: const Key('profile_notifications_switch'),
                      value: notifPrefs.notificationsEnabled,
                      secondary: Icon(
                        notifPrefs.notificationsEnabled
                            ? Icons.notifications_active_outlined
                            : Icons.notifications_off_outlined,
                        color: AppColors.oxblood,
                      ),
                      title: const Text('Push Notifications'),
                      subtitle: Text(
                        notifPrefs.notificationsEnabled
                            ? 'Receive order, ride, and account alerts'
                            : 'Paused — alerts still stay in your bell inbox',
                      ),
                      onChanged: (enabled) => ref
                          .read(notificationPreferencesProvider.notifier)
                          .setNotificationsEnabled(enabled),
                    ),
                    const Divider(height: 1),
                    SwitchListTile(
                      key: const Key('profile_notification_sound_switch'),
                      value: notifPrefs.shouldPlaySound,
                      secondary: Icon(
                        notifPrefs.shouldPlaySound
                            ? Icons.volume_up_outlined
                            : Icons.volume_off_outlined,
                        color: notifPrefs.notificationsEnabled
                            ? AppColors.oxblood
                            : AppColors.muted,
                      ),
                      title: const Text('Notification Sound'),
                      subtitle: Text(
                        !notifPrefs.notificationsEnabled
                            ? 'Turn on notifications above to enable sound'
                            : notifPrefs.soundEnabled
                                ? 'Play a chime when new notifications arrive'
                                : 'Silent — notifications arrive without sound',
                      ),
                      onChanged: notifPrefs.notificationsEnabled
                          ? (enabled) => ref
                              .read(notificationPreferencesProvider.notifier)
                              .setSoundEnabled(enabled)
                          : null,
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 20),
              Text(
                'Appearance',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: SwitchListTile(
                  key: const Key('profile_dark_mode_switch'),
                  value: isDarkMode,
                  secondary: Icon(
                    isDarkMode
                        ? Icons.dark_mode_outlined
                        : Icons.light_mode_outlined,
                    color: AppColors.oxblood,
                  ),
                  title: const Text('Dark Mode'),
                  subtitle: Text(
                    isDarkMode
                        ? 'Dark theme active — switch off for bright mode'
                        : 'Bright theme active — switch on for dark mode',
                  ),
                  onChanged: (dark) =>
                      ref.read(themeModeProvider.notifier).setDarkMode(dark),
                ),
              ),
              const SizedBox(height: 20),
              Text(
                'Privacy & Data',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: ListTile(
                  leading: const Icon(
                    Icons.privacy_tip_outlined,
                    color: AppColors.oxblood,
                  ),
                  title: const Text('Privacy & Data'),
                  subtitle: const Text(
                    'Consents, scan data and your NDPA rights',
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => context.push('/profile/privacy'),
                ),
              ),
              const SizedBox(height: 20),
              Text(
                'Help & Support',
                style: AppTextStyles.heading(fontSize: 18),
              ),
              const SizedBox(height: 8),
              Card(
                child: ListTile(
                  key: const Key('profile_support_tile'),
                  leading: const Icon(
                    Icons.support_agent_outlined,
                    color: AppColors.oxblood,
                  ),
                  title: const Text('Help, Support & Disputes'),
                  subtitle: const Text(
                    'Contact TailorFit support, track tickets, or raise an order dispute',
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => context.push('/support'),
                ),
              ),
              if (footer != null) ...[
                const SizedBox(height: 20),
                footer!,
              ],
            ],
          ),
        );
      },
    );
  }
}

class _DueDiligenceCard extends StatelessWidget {
  final DueDiligenceStatus status;

  const _DueDiligenceCard({required this.status});

  @override
  Widget build(BuildContext context) {
    final badgeColor = switch (status.level) {
      DueDiligenceLevel.verified => AppColors.success,
      DueDiligenceLevel.basic => AppColors.gold,
      DueDiligenceLevel.none => AppColors.muted,
    };

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Due Diligence Level',
                    style: AppTextStyles.label(
                      fontSize: 13,
                      color: AppColors.muted,
                    ),
                  ),
                ),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                  decoration: BoxDecoration(
                    color: badgeColor.withValues(alpha: 0.15),
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: Text(
                    status.level.label,
                    style: AppTextStyles.label(
                      fontSize: 12,
                      color: badgeColor,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
            if (status.missing.isNotEmpty) ...[
              const SizedBox(height: 10),
              Text(
                'Still needed:',
                style: AppTextStyles.label(fontSize: 12, color: AppColors.ink),
              ),
              const SizedBox(height: 4),
              for (final item in status.missing)
                Padding(
                  padding: const EdgeInsets.only(bottom: 2),
                  child: Text(
                    '• $item',
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.muted,
                    ),
                  ),
                ),
            ],
          ],
        ),
      ),
    );
  }
}
