/// Resolves the destination route when a user taps a push or in-app notification.
///
/// TODO(api-contract): Notifications carry no `type` field yet in `contracts/openapi.yaml`.
/// Replace title matching with a typed notification payload field once the API adds one.
abstract final class NotificationRouteResolver {
  static const String securityAlertsRoute = '/profile/security';
  static const String measurementsRoute = '/customer/measure';
  static const String measurementReminderTitle =
      'Time to update your measurements';

  static const Set<String> securityAlertTitles = {
    'New device signed in',
    'Unusual sign-in location',
    'Someone is trying to sign in to your account',
    'Your TailorFit account is dormant',
  };

  static String? routeForTitle(String? title) {
    if (title == null) return null;
    final normalized = title.trim();
    if (securityAlertTitles.contains(normalized)) {
      return securityAlertsRoute;
    }
    if (normalized == measurementReminderTitle) return measurementsRoute;
    return null;
  }

  static String? routeForPayload(Map<String, dynamic> payload) {
    final title = payload['title'] ?? payload['Title'];
    return routeForTitle(title?.toString());
  }
}
