import '../../../auth/domain/entities/user_role.dart';

/// Decides whether an incoming notification should trigger a refresh of a
/// customer order view (or the Customer Orders tab when [currentOrderId] is
/// null).
///
/// Applies only to [UserRole.customer]. When [currentOrderId] and
/// [notificationOrderId] are both set, matches that exact order; otherwise
/// falls back to customer order notification title matching.
bool shouldRefreshCustomerOrderForNotification({
  String? currentOrderId,
  required UserRole? role,
  required String? title,
  required String? notificationOrderId,
}) {
  if (role != UserRole.customer) return false;
  final trimmedOrderId = notificationOrderId?.trim();
  final hasNotificationOrderId =
      trimmedOrderId != null && trimmedOrderId.isNotEmpty;

  if (currentOrderId != null && currentOrderId.isNotEmpty) {
    if (hasNotificationOrderId) {
      return trimmedOrderId == currentOrderId;
    }
    return NotificationRouteResolver.isCustomerOrderRefreshTitle(title, role);
  }

  return hasNotificationOrderId ||
      NotificationRouteResolver.isCustomerOrderRefreshTitle(title, role);
}

/// Resolves the destination route when a user taps a push or in-app notification.
abstract final class NotificationRouteResolver {
  static const String securityAlertsRoute = '/profile/security';
  static const String measurementsRoute = '/customer/measure';
  static const String customerOrdersRoute = '/customer?tab=orders';
  static String customerOrderDetailRoute(String orderId) =>
      '/customer/orders/$orderId';
  static const String tailorOrdersNewRoute = '/tailor?tab=orders&segment=new';
  static const String tailorOrdersInProgressRoute =
      '/tailor?tab=orders&segment=in_progress';

  static const String measurementReminderTitle =
      'Time to update your measurements';
  static const String newOrderTitle = 'New order';

  static const Set<String> securityAlertTitles = {
    'New device signed in',
    'Unusual sign-in location',
    'Someone is trying to sign in to your account',
    'Your TailorFit account is dormant',
  };

  static const Set<String> tailorOrdersInProgressTitles = {
    'Payment received',
    'Material received',
    'Fabric on its way',
    'Rider on the way',
    'New handover code',
    'Changes requested',
    'Order disputed',
    'Order cancelled',
  };

  static const Set<String> trackingRefreshTitles = {
    'New handover code',
    'Rider on the way',
  };

  static const Set<String> customerTrackingRefreshTitles = {
    'New handover code',
    'Your rider is confirmed',
    'Rider on the way',
    'Material pickup',
    'Fabric collected',
    'Out for delivery',
    'Delivered',
  };

  static const Set<String> customerOrderRefreshTitles = {
    'Order accepted',
    'Payment received',
    'Material pickup',
    'Your rider is confirmed',
    'Fabric collected',
    'Material received',
    'Completion date set',
    'Cutting started',
    'Sewing',
    'Fitting and quality check',
    'Ready',
    'Ready to collect',
    'Out for delivery',
    'Delivered',
    'Collected',
    'Order completed',
    'Order declined',
    'Order cancelled',
    'Order disputed',
    'Changes requested',
    'New handover code',
  };

  static bool isTailorOrderNotificationTitle(String? title, UserRole? role) {
    if (role != UserRole.tailor || title == null) return false;
    final normalized = title.trim();
    return normalized == newOrderTitle ||
        tailorOrdersInProgressTitles.contains(normalized);
  }

  static bool isTrackingRefreshTitle(String? title, UserRole? role) {
    if (role != UserRole.tailor || title == null) return false;
    return trackingRefreshTitles.contains(title.trim());
  }

  static bool isCustomerTrackingRefreshTitle(String? title, UserRole? role) {
    if (role != UserRole.customer || title == null) return false;
    return customerTrackingRefreshTitles.contains(title.trim());
  }

  static bool isCustomerOrderRefreshTitle(String? title, UserRole? role) {
    if (role != UserRole.customer || title == null) return false;
    return customerOrderRefreshTitles.contains(title.trim());
  }

  static String? routeForTitle(
    String? title,
    UserRole? role, {
    String? orderId,
  }) {
    final normalized = title?.trim();
    if (normalized != null && securityAlertTitles.contains(normalized)) {
      return securityAlertsRoute;
    }
    if (normalized == measurementReminderTitle) return measurementsRoute;

    if (role == UserRole.tailor) {
      if (normalized == newOrderTitle) return tailorOrdersNewRoute;
      if (normalized != null &&
          tailorOrdersInProgressTitles.contains(normalized)) {
        return tailorOrdersInProgressRoute;
      }
      return null;
    }

    if (role == UserRole.customer) {
      final trimmedOrderId = orderId?.trim();
      if (trimmedOrderId != null && trimmedOrderId.isNotEmpty) {
        return customerOrderDetailRoute(trimmedOrderId);
      }
      if (normalized != null &&
          customerOrderRefreshTitles.contains(normalized)) {
        return customerOrdersRoute;
      }
    }

    return null;
  }

  static String? routeForPayload(
    Map<String, dynamic> payload,
    UserRole? role,
  ) {
    final title = payload['title'] ?? payload['Title'];
    final orderId = payload['orderId'] ?? payload['OrderId'];
    return routeForTitle(
      title?.toString(),
      role,
      orderId: orderId?.toString(),
    );
  }
}
