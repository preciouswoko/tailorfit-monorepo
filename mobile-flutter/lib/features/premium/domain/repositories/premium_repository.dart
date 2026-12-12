import '../entities/premium_entities.dart';

abstract interface class PremiumRepository {
  Future<PremiumSubscription> getMySubscription();

  Future<PremiumCheckout> startCheckout();

  Future<PremiumSubscription> cancelRenewal();

  Future<PremiumManageLink> getManageLink();

  Future<ScanQuota> getMyScanQuota();
}

/// Thin launcher for opening Paystack's card-management page externally.
abstract interface class PremiumExternalLauncher {
  Future<bool> openExternalUrl(String url);
}
