/// Subscription status from `contracts/openapi.yaml` (`PremiumStatus`).
enum PremiumStatus {
  none('None', 'Free plan'),
  pending('Pending', 'Confirming payment'),
  active('Active', 'Active'),
  nonRenewing('NonRenewing', 'Ending soon'),
  pastDue('PastDue', 'Payment issue'),
  ended('Ended', 'Ended');

  final String apiValue;
  final String label;

  const PremiumStatus(this.apiValue, this.label);

  static PremiumStatus fromApi(String? raw) {
    final normalized = (raw ?? '').trim().toLowerCase();
    for (final value in values) {
      if (value.apiValue.toLowerCase() == normalized) return value;
    }
    return PremiumStatus.none;
  }
}

/// Customer's TailorFit Premium state (`GET /api/subscriptions/me`).
class PremiumSubscription {
  final bool isPremium;
  final PremiumStatus status;
  final DateTime? premiumUntilUtc;
  final DateTime? renewsAtUtc;
  final bool available;
  final int priceMinor;
  final String currency;
  final int freeScansPerMonth;
  final bool canCancel;
  final bool hasPendingCheckout;

  const PremiumSubscription({
    required this.isPremium,
    required this.status,
    this.premiumUntilUtc,
    this.renewsAtUtc,
    required this.available,
    required this.priceMinor,
    required this.currency,
    required this.freeScansPerMonth,
    required this.canCancel,
    required this.hasPendingCheckout,
  });

  /// True when the subscription is neither Premium nor awaiting a checkout.
  bool get isNotSubscribed =>
      !isPremium &&
      !hasPendingCheckout &&
      (status == PremiumStatus.none || status == PremiumStatus.ended);

  /// Plain-language status shown on the customer Profile row.
  String get profileSubtitle {
    if (status == PremiumStatus.pastDue) {
      return 'Renewal failed — update your card';
    }
    if (status == PremiumStatus.pending || hasPendingCheckout) {
      return 'Confirming payment';
    }
    if (isPremium && status == PremiumStatus.nonRenewing) {
      return 'Active (renewal off)';
    }
    if (isPremium) {
      return 'Active · Unlimited body scans';
    }
    if (!available) {
      return 'Not available right now';
    }
    return 'Free plan · $freeScansPerMonth scans/month';
  }
}

/// Paystack checkout started by `POST /api/subscriptions/me/checkout`.
class PremiumCheckout {
  final String reference;
  final String authorizationUrl;
  final String? accessCode;
  final int amountMinor;
  final String currency;

  const PremiumCheckout({
    required this.reference,
    required this.authorizationUrl,
    this.accessCode,
    required this.amountMinor,
    required this.currency,
  });
}

/// Paystack card-management URL from `GET /api/subscriptions/me/manage-link`.
class PremiumManageLink {
  final String url;

  const PremiumManageLink({required this.url});
}

/// Monthly body-scan allowance from `GET /api/scans/me/quota`.
class ScanQuota {
  final bool isPremium;
  final int freeScansPerMonth;
  final int extraScansThisMonth;
  final int usedThisMonth;
  final int? remaining;
  final DateTime resetsAtUtc;

  const ScanQuota({
    required this.isPremium,
    required this.freeScansPerMonth,
    required this.extraScansThisMonth,
    required this.usedThisMonth,
    required this.remaining,
    required this.resetsAtUtc,
  });

  int get totalAllowanceThisMonth => freeScansPerMonth + extraScansThisMonth;

  bool get isUnlimited => isPremium || remaining == null;

  bool get isExhausted => !isUnlimited && (remaining ?? 0) <= 0;
}

/// Formats UTC dates concisely for Premium/quota copy, e.g. `1 Jan 2027`.
String formatPremiumDate(DateTime utc) {
  const months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];
  final local = utc.toLocal();
  return '${local.day} ${months[local.month - 1]} ${local.year}';
}
