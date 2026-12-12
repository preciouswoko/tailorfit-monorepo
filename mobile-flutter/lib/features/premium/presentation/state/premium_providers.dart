import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../../core/config/app_config.dart';
import '../../../../core/network/api_client.dart';
import '../../../../shared/widgets/paystack_webview_page.dart';
import '../../data/datasources/premium_remote_datasource.dart';
import '../../data/repositories/premium_repository_impl.dart';
import '../../domain/entities/premium_entities.dart';
import '../../domain/repositories/premium_repository.dart';

class UrlLauncherPremiumExternalLauncher implements PremiumExternalLauncher {
  const UrlLauncherPremiumExternalLauncher();

  @override
  Future<bool> openExternalUrl(String url) async {
    final uri = Uri.tryParse(url.trim());
    if (uri == null || (uri.scheme != 'https' && uri.scheme != 'http')) {
      return false;
    }
    return launchUrl(uri, mode: LaunchMode.externalApplication);
  }
}

final premiumRepositoryProvider = Provider<PremiumRepository>((ref) {
  return PremiumRepositoryImpl(
    PremiumRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final premiumExternalLauncherProvider =
    Provider<PremiumExternalLauncher>((ref) {
  return const UrlLauncherPremiumExternalLauncher();
});

/// Poll interval for `GET /api/subscriptions/me` after Paystack checkout closes.
final premiumPollIntervalProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 2);
});

/// Up to 60 seconds at 2-second spacing.
final premiumPollMaxAttemptsProvider = Provider<int>((ref) {
  return 30;
});

/// Poll attempts before showing a "Didn't finish paying?" exit button (~10s).
final premiumPollBailoutAfterAttemptsProvider = Provider<int>((ref) {
  return 5;
});

/// Opens the Paystack checkout WebView; overridable in widget tests.
typedef PremiumCheckoutLauncher = Future<void> Function(
  BuildContext context,
  String authorizationUrl,
  String callbackUrl,
);

final premiumCheckoutLauncherProvider =
    Provider<PremiumCheckoutLauncher>((ref) {
  return (context, authorizationUrl, callbackUrl) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => PaystackWebViewPage(
          authorizationUrl: authorizationUrl,
          callbackUrl: callbackUrl,
        ),
      ),
    );
  };
});

final premiumCallbackUrlProvider = Provider<String>((ref) {
  return ref.watch(appConfigProvider).paymentCallbackUrl;
});

/// Single shared `AsyncNotifier` watched by Home, Profile, Measure, and the
/// Premium screen. Refresh on app resume, notifications, checkout, and cancel.
class PremiumStatusNotifier extends AsyncNotifier<PremiumSubscription> {
  @override
  Future<PremiumSubscription> build() {
    return ref.watch(premiumRepositoryProvider).getMySubscription();
  }

  Future<PremiumSubscription?> refresh({bool silent = false}) async {
    if (!silent) {
      state = const AsyncLoading();
    }
    try {
      final latest = await ref.read(premiumRepositoryProvider).getMySubscription();
      state = AsyncData(latest);
      return latest;
    } catch (err, st) {
      if (!silent || !state.hasValue) {
        state = AsyncError(err, st);
      }
      return null;
    }
  }

  void setSubscription(PremiumSubscription updated) {
    state = AsyncData(updated);
  }

  Future<PremiumSubscription> cancelRenewal() async {
    final updated = await ref.read(premiumRepositoryProvider).cancelRenewal();
    state = AsyncData(updated);
    return updated;
  }
}

final premiumStatusProvider =
    AsyncNotifierProvider<PremiumStatusNotifier, PremiumSubscription>(
  PremiumStatusNotifier.new,
);

/// Customer's remaining body scans for the current calendar month (UTC).
class ScanQuotaNotifier extends AsyncNotifier<ScanQuota> {
  @override
  Future<ScanQuota> build() {
    return ref.watch(premiumRepositoryProvider).getMyScanQuota();
  }

  Future<ScanQuota?> refresh({bool silent = false}) async {
    if (!silent) {
      state = const AsyncLoading();
    }
    try {
      final latest = await ref.read(premiumRepositoryProvider).getMyScanQuota();
      state = AsyncData(latest);
      return latest;
    } catch (err, st) {
      if (!silent || !state.hasValue) {
        state = AsyncError(err, st);
      }
      return null;
    }
  }
}

final scanQuotaProvider =
    AsyncNotifierProvider<ScanQuotaNotifier, ScanQuota>(
  ScanQuotaNotifier.new,
);
