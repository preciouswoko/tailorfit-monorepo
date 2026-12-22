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
  static const String supportCenterRoute = '/support';
  static const String measurementsRoute = '/customer/measure';
  static const String customerOrdersRoute = '/customer?tab=orders';
  static const String customerCustomRequestsRoute = '/customer/custom-requests';
  static const String customerPremiumRoute = '/customer/premium';
  static String customerOrderDetailRoute(String orderId) =>
      '/customer/orders/$orderId';
  static const String tailorOrdersNewRoute = '/tailor?tab=orders&segment=new';
  static const String tailorOrdersInProgressRoute =
      '/tailor?tab=orders&segment=in_progress';
  static const String tailorCustomRequestsRoute = '/tailor/custom-requests';
  static String tailorOrderDetailRoute(String orderId) =>
      '/tailor/orders/$orderId';
  static const String riderTripsRoute = '/rider?tab=trips';
  static String riderTripDetailRoute(String tripId) => '/rider/trips/$tripId';
  static String riderOfferHighlightRoute(String tripId) =>
      '/rider?tab=trips&offerTripId=${Uri.encodeQueryComponent(tripId)}';
  static String riderOrderLookupRoute(String orderId) =>
      '/rider?tab=trips&orderId=${Uri.encodeQueryComponent(orderId)}';

  static const String measurementReminderTitle =
      'Time to update your measurements';
  static const String scanRetakeTitle = 'Please Retake Your Body Scan';
  static const String newOrderTitle = 'New order';
  static const String newCustomRequestTitle = 'New custom design request';
  static const String quotePickedTitle = 'Your quote was picked';
  static const String newQuoteOnDesignTitle = 'New quote on your design';
  static const String riderNewJobTitle = 'New delivery job';
  static const String riderTripReassignedTitle = 'Trip reassigned';
  static const String welcomePremiumTitle = 'Welcome to TailorFit Premium';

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
    'New date accepted',
    'New date rejected',
    'Order is late',
    'Coming back to you',
  };

  static const Set<String> trackingRefreshTitles = {
    'New handover code',
    'Rider on the way',
    'Coming back to you',
  };

  static const Set<String> customerTrackingRefreshTitles = {
    'New handover code',
    'Your rider is confirmed',
    'Rider on the way',
    'Material pickup',
    'Fabric collected',
    'Out for delivery',
    'Delivered',
    'We missed you',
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
    'Your tailor asks for more time',
    'Your order is late',
    'We missed you',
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

  static bool isCustomerPremiumRefreshTitle(String? title, UserRole? role) {
    if (role != UserRole.customer || title == null) return false;
    return title.trim().toLowerCase() == welcomePremiumTitle.toLowerCase();
  }

  static bool isRiderOfferNotification(String? title, UserRole? role) {
    if (role != UserRole.rider || title == null) return false;
    return title.trim().toLowerCase() == riderNewJobTitle.toLowerCase();
  }

  static bool isRiderTripRefreshNotification({
    required UserRole? role,
    required String? title,
    String? tripId,
    String? orderId,
  }) {
    if (role != UserRole.rider) return false;
    if ((tripId?.trim().isNotEmpty ?? false) ||
        (orderId?.trim().isNotEmpty ?? false)) {
      return true;
    }
    final normalized = title?.trim().toLowerCase();
    return normalized == riderNewJobTitle.toLowerCase() ||
        normalized == riderTripReassignedTitle.toLowerCase() ||
        normalized == 'new trip assigned';
  }

  static String? routeForTitle(
    String? title,
    UserRole? role, {
    String? orderId,
    String? tripId,
  }) {
    final normalized = title?.trim();
    if (normalized != null && securityAlertTitles.contains(normalized)) {
      return securityAlertsRoute;
    }
    if (normalized == measurementReminderTitle ||
        normalized == scanRetakeTitle) {
      return measurementsRoute;
    }
    if (normalized != null) {
      final lower = normalized.toLowerCase();
      if (lower.startsWith('support ticket') ||
          lower.contains('ticket reopened') ||
          lower.contains('claim') ||
          (lower.contains('dispute') && lower != 'order disputed')) {
        return supportCenterRoute;
      }
    }

    if (role == UserRole.tailor) {
      if (normalized == newCustomRequestTitle) {
        return tailorCustomRequestsRoute;
      }
      if (normalized == quotePickedTitle) {
        final trimmedOrderId = orderId?.trim();
        if (trimmedOrderId != null && trimmedOrderId.isNotEmpty) {
          return tailorOrderDetailRoute(trimmedOrderId);
        }
        return tailorOrdersInProgressRoute;
      }
      if (normalized == newOrderTitle) return tailorOrdersNewRoute;
      if (normalized != null &&
          tailorOrdersInProgressTitles.contains(normalized)) {
        return tailorOrdersInProgressRoute;
      }
      return null;
    }

    if (role == UserRole.customer) {
      if (normalized != null &&
          normalized.toLowerCase() == newQuoteOnDesignTitle.toLowerCase()) {
        return customerCustomRequestsRoute;
      }
      if (normalized != null &&
          normalized.toLowerCase() == welcomePremiumTitle.toLowerCase()) {
        return customerPremiumRoute;
      }
      final trimmedOrderId = orderId?.trim();
      if (trimmedOrderId != null && trimmedOrderId.isNotEmpty) {
        return customerOrderDetailRoute(trimmedOrderId);
      }
      if (normalized != null &&
          customerOrderRefreshTitles.contains(normalized)) {
        return customerOrdersRoute;
      }
      return null;
    }

    if (role == UserRole.rider) {
      final trimmedTripId = tripId?.trim();
      final trimmedOrderId = orderId?.trim();
      final isNewJob = normalized != null &&
          normalized.toLowerCase() == riderNewJobTitle.toLowerCase();

      if (trimmedTripId != null && trimmedTripId.isNotEmpty) {
        if (isNewJob) {
          return riderOfferHighlightRoute(trimmedTripId);
        }
        return riderTripDetailRoute(trimmedTripId);
      }
      if (isNewJob) {
        return riderTripsRoute;
      }
      if (trimmedOrderId != null && trimmedOrderId.isNotEmpty) {
        return riderOrderLookupRoute(trimmedOrderId);
      }
      if (normalized != null &&
          normalized.toLowerCase() == riderTripReassignedTitle.toLowerCase()) {
        return riderTripsRoute;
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
    final tripId = payload['tripId'] ?? payload['TripId'];
    return routeForTitle(
      title?.toString(),
      role,
      orderId: orderId?.toString(),
      tripId: tripId?.toString(),
    );
  }
}
