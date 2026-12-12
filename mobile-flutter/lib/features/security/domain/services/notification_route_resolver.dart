import '../../../auth/domain/entities/user_role.dart';

/// Resolves the destination route when a user taps a push or in-app notification.
///
/// TODO(api-contract): Notifications carry no `type` or `orderId` field yet in
/// `contracts/openapi.yaml`. Replace title matching with typed payload fields
/// once the API adds them.
abstract final class NotificationRouteResolver {
  static const String securityAlertsRoute = '/profile/security';
  static const String measurementsRoute = '/customer/measure';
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

  static const Set<String> customerOrderRefreshTitles = {
    'Order accepted',
    'Payment received',
    'Order declined',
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

  static bool isCustomerOrderRefreshTitle(String? title, UserRole? role) {
    if (role != UserRole.customer || title == null) return false;
    return customerOrderRefreshTitles.contains(title.trim());
  }

  static String? routeForTitle(String? title, UserRole? role) {
    if (title == null) return null;
    final normalized = title.trim();
    if (securityAlertTitles.contains(normalized)) {
      return securityAlertsRoute;
    }
    if (normalized == measurementReminderTitle) return measurementsRoute;
    if (role == UserRole.tailor) {
      if (normalized == newOrderTitle) return tailorOrdersNewRoute;
      if (tailorOrdersInProgressTitles.contains(normalized)) {
        return tailorOrdersInProgressRoute;
      }
    }
    return null;
  }

  static String? routeForPayload(
    Map<String, dynamic> payload,
    UserRole? role,
  ) {
    final title = payload['title'] ?? payload['Title'];
    return routeForTitle(title?.toString(), role);
  }
}
