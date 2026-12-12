import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/utils/relative_time.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../security/domain/services/notification_route_resolver.dart';
import '../../domain/entities/app_notification.dart';
import '../state/notifications_provider.dart';

/// Notification centre shared by the Customer, Tailor and Rider modes.
class NotificationsPage extends ConsumerStatefulWidget {
  const NotificationsPage({super.key});

  @override
  ConsumerState<NotificationsPage> createState() => _NotificationsPageState();
}

class _NotificationsPageState extends ConsumerState<NotificationsPage> {
  final Set<String> _expanded = {};
  bool _markingAll = false;

  @override
  void initState() {
    super.initState();
    Future.microtask(
      () => ref.read(notificationsControllerProvider.notifier).refresh(),
    );
  }

  Future<void> _refresh() =>
      ref.read(notificationsControllerProvider.notifier).refresh(silent: true);

  Future<void> _markAllRead() async {
    setState(() => _markingAll = true);
    final marked =
        await ref.read(notificationsControllerProvider.notifier).markAllRead();
    if (!mounted) return;
    setState(() => _markingAll = false);
    if (marked == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text("Couldn't mark everything read. Please try again."),
        ),
      );
    }
  }

  Future<void> _open(AppNotification notification) async {
    final outcome = await ref
        .read(notificationsControllerProvider.notifier)
        .markRead(notification.id);
    if (!mounted) return;

    if (outcome == MarkReadOutcome.failed) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text("Couldn't mark this notification read."),
        ),
      );
    } else if (outcome == MarkReadOutcome.gone) {
      return;
    }

    final role = ref.read(authControllerProvider).session?.role;
    final route = NotificationRouteResolver.routeForTitle(
      notification.title,
      role,
      orderId: notification.orderId,
      tripId: notification.tripId,
    );
    if (route != null) {
      if (route.startsWith('/tailor?') ||
          route.startsWith('/customer?') ||
          route.startsWith('/rider?')) {
        context.go(route);
      } else {
        context.push(route);
      }
      return;
    }

    setState(() {
      if (!_expanded.remove(notification.id)) _expanded.add(notification.id);
    });
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(notificationsControllerProvider);
    final canMarkAll = state.canMarkAllRead && !_markingAll;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Notifications'),
        actions: [
          TextButton(
            key: const Key('mark_all_read_button'),
            style: TextButton.styleFrom(
              foregroundColor: AppColors.champagne,
              disabledForegroundColor:
                  AppColors.champagne.withValues(alpha: 0.45),
            ),
            onPressed: canMarkAll ? _markAllRead : null,
            child: const Text('Mark all as read'),
          ),
        ],
      ),
      body: _buildBody(state),
    );
  }

  Widget _buildBody(NotificationsState state) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(error: state.error!, onRetry: _refresh);
    }
    if (!state.hasLoaded) {
      return const RingTLoadingView(message: 'Loading notifications...');
    }

    if (state.items.isEmpty) {
      return RefreshIndicator(
        color: AppColors.oxblood,
        onRefresh: _refresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: const [
            SizedBox(height: 120),
            EmptyStateView(
              icon: Icons.notifications_none_rounded,
              title: "You're all caught up",
              message: 'New notifications will appear here.',
            ),
          ],
        ),
      );
    }

    final showLatestNote =
        state.items.length >= NotificationsController.pageSize;

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: _refresh,
      child: ListView.separated(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(16),
        itemCount: state.items.length + (showLatestNote ? 1 : 0),
        separatorBuilder: (_, __) => const SizedBox(height: 8),
        itemBuilder: (context, index) {
          if (index == state.items.length) {
            return Padding(
              padding: const EdgeInsets.symmetric(vertical: 8),
              child: Text(
                'Showing your latest 50 notifications.',
                textAlign: TextAlign.center,
                style: AppTextStyles.body(
                  fontSize: 12,
                  color: AppColors.muted,
                ),
              ),
            );
          }
          final notification = state.items[index];
          return _NotificationCard(
            notification: notification,
            expanded: _expanded.contains(notification.id),
            onTap: () => _open(notification),
          );
        },
      ),
    );
  }
}

class _NotificationCard extends StatelessWidget {
  final AppNotification notification;
  final bool expanded;
  final VoidCallback onTap;

  const _NotificationCard({
    required this.notification,
    required this.expanded,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final unread = !notification.read;

    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Padding(
                padding: const EdgeInsets.only(top: 5, right: 10),
                child: Container(
                  width: 8,
                  height: 8,
                  decoration: BoxDecoration(
                    color: unread ? AppColors.gold : Colors.transparent,
                    shape: BoxShape.circle,
                  ),
                ),
              ),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      notification.title,
                      style: AppTextStyles.body(
                        fontWeight: unread ? FontWeight.w700 : FontWeight.w500,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      relativeTime(notification.createdAtUtc),
                      style: AppTextStyles.body(
                        fontSize: 12,
                        color: AppColors.muted,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      notification.body,
                      maxLines: expanded ? null : 2,
                      overflow: expanded ? null : TextOverflow.ellipsis,
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.muted,
                      ),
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
