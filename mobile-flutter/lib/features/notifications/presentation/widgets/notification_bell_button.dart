import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../state/notifications_provider.dart';

/// App-bar bell with an unread badge, shared by the Customer, Tailor and Rider shells.
class NotificationBellButton extends ConsumerWidget {
  const NotificationBellButton({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final unread = ref.watch(notificationsControllerProvider).unreadCount;
    final badge = unread > 9 ? '9+' : '$unread';

    return MergeSemantics(
      child: Semantics(
        label: 'Notifications, $unread unread',
        button: true,
        child: Stack(
          clipBehavior: Clip.none,
          children: [
            IconButton(
              key: const Key('notification_bell_button'),
              icon: const Icon(
                Icons.notifications_outlined,
                color: AppColors.champagne,
              ),
              onPressed: () => context.push('/notifications'),
            ),
            if (unread > 0)
              Positioned(
                right: 4,
                top: 4,
                child: IgnorePointer(
                  child: Container(
                    key: const Key('notification_badge'),
                    constraints: const BoxConstraints(minWidth: 18),
                    padding:
                        const EdgeInsets.symmetric(horizontal: 5, vertical: 1),
                    decoration: BoxDecoration(
                      color: AppColors.champagne,
                      borderRadius: BorderRadius.circular(10),
                      border: Border.all(color: AppColors.oxblood),
                    ),
                    child: Text(
                      badge,
                      textAlign: TextAlign.center,
                      style: AppTextStyles.label(
                        fontSize: 10,
                        color: AppColors.oxblood,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
