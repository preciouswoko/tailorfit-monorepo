import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/premium_entities.dart';
import '../state/premium_providers.dart';

enum _CheckoutOverlayState {
  none,
  confirming,
  succeeded,
  timedOut,
  failed,
}

/// Customer TailorFit Premium screen (`/customer/premium`).
class PremiumPage extends ConsumerStatefulWidget {
  const PremiumPage({super.key});

  @override
  ConsumerState<PremiumPage> createState() => _PremiumPageState();
}

class _PremiumPageState extends ConsumerState<PremiumPage> {
  _CheckoutOverlayState _overlayState = _CheckoutOverlayState.none;
  bool _actionBusy = false;
  String? _bannerError;
  bool _autoPollStarted = false;
  bool _disposed = false;
  bool _pollWasNonRenewing = false;
  DateTime? _pollBaselineUntilUtc;
  int _pollToken = 0;
  bool _showPollBailout = false;

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }

  Future<void> _refresh() async {
    setState(() => _bannerError = null);
    await Future.wait([
      ref.read(premiumStatusProvider.notifier).refresh(silent: false),
      ref.read(scanQuotaProvider.notifier).refresh(silent: true),
    ]);
  }

  Future<void> _startUpgrade(PremiumSubscription current) async {
    if (_actionBusy) return;
    setState(() {
      _actionBusy = true;
      _bannerError = null;
    });

    try {
      final checkout =
          await ref.read(premiumRepositoryProvider).startCheckout();
      if (!mounted) return;

      final launcher = ref.read(premiumCheckoutLauncherProvider);
      final callbackUrl = ref.read(premiumCallbackUrlProvider);
      await launcher(context, checkout.authorizationUrl, callbackUrl);
      if (!mounted) return;

      _pollWasNonRenewing = current.status == PremiumStatus.nonRenewing;
      _pollBaselineUntilUtc = current.premiumUntilUtc;
      setState(() => _actionBusy = false);
      await _pollConfirmation();
    } on ConflictFailure catch (f) {
      if (!mounted) return;
      setState(() {
        _actionBusy = false;
        _bannerError = f.message;
      });
      await ref.read(premiumStatusProvider.notifier).refresh(silent: true);
    } on ServerFailure {
      if (!mounted) return;
      setState(() {
        _actionBusy = false;
        _bannerError = 'Payments are unavailable right now, try again later.';
      });
    } on AppFailure catch (f) {
      if (!mounted) return;
      setState(() {
        _actionBusy = false;
        _bannerError = f.message;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _actionBusy = false;
        _bannerError = 'Could not start Premium checkout. Please try again.';
      });
    }
  }

  bool _isConfirmationSuccess(PremiumSubscription latest) {
    if (!latest.isPremium) return false;
    if (!_pollWasNonRenewing) return true;
    if (latest.status == PremiumStatus.active) return true;
    if (_pollBaselineUntilUtc != null &&
        latest.premiumUntilUtc != null &&
        latest.premiumUntilUtc!.isAfter(_pollBaselineUntilUtc!)) {
      return true;
    }
    return !latest.hasPendingCheckout;
  }

  void _cancelPolling() {
    _pollToken++;
    _autoPollStarted = true;
    setState(() {
      _showPollBailout = false;
      _overlayState = _CheckoutOverlayState.none;
    });
  }

  Future<void> _pollConfirmation() async {
    if (_disposed || !mounted) return;
    final token = ++_pollToken;
    setState(() {
      _overlayState = _CheckoutOverlayState.confirming;
      _showPollBailout = false;
      _bannerError = null;
    });

    final repo = ref.read(premiumRepositoryProvider);
    final interval = ref.read(premiumPollIntervalProvider);
    final maxAttempts = ref.read(premiumPollMaxAttemptsProvider);
    final bailoutAfter = ref.read(premiumPollBailoutAfterAttemptsProvider);

    for (var attempt = 0; attempt < maxAttempts; attempt++) {
      if (_disposed || !mounted || token != _pollToken) return;
      try {
        final latest = await repo.getMySubscription();
        if (_disposed || !mounted || token != _pollToken) return;
        ref.read(premiumStatusProvider.notifier).setSubscription(latest);

        if (_isConfirmationSuccess(latest)) {
          unawaited(
            ref.read(scanQuotaProvider.notifier).refresh(silent: true),
          );
          setState(() {
            _showPollBailout = false;
            _overlayState = _CheckoutOverlayState.succeeded;
          });
          return;
        }

        final abandonedOrFailed = !latest.hasPendingCheckout &&
            (latest.status == PremiumStatus.none ||
                latest.status == PremiumStatus.ended);
        if (abandonedOrFailed) {
          setState(() {
            _showPollBailout = false;
            _overlayState = _CheckoutOverlayState.failed;
          });
          return;
        }
      } on AppFailure {
        // Keep polling transiently until the window finishes.
      } catch (_) {
        // Ignore transient hiccups while confirming with Paystack.
      }

      if (attempt + 1 < maxAttempts) {
        if (!_showPollBailout && attempt + 1 >= bailoutAfter && mounted) {
          setState(() => _showPollBailout = true);
        }
        await Future<void>.delayed(interval);
      }
    }

    if (_disposed || !mounted || token != _pollToken) return;
    setState(() {
      _showPollBailout = false;
      _overlayState = _CheckoutOverlayState.timedOut;
    });
  }

  Future<void> _openManageCardLink() async {
    if (_actionBusy) return;
    setState(() {
      _actionBusy = true;
      _bannerError = null;
    });
    try {
      final link = await ref.read(premiumRepositoryProvider).getManageLink();
      if (!mounted) return;
      final opened = await ref
          .read(premiumExternalLauncherProvider)
          .openExternalUrl(link.url);
      if (!mounted) return;
      if (!opened) {
        setState(() {
          _bannerError = 'Could not open the Paystack card page.';
        });
      }
    } on ConflictFailure catch (f) {
      if (!mounted) return;
      setState(() => _bannerError = f.message);
      await ref.read(premiumStatusProvider.notifier).refresh(silent: true);
    } on ServerFailure {
      if (!mounted) return;
      setState(() {
        _bannerError =
            'Card management is unavailable right now, try again later.';
      });
    } on AppFailure catch (f) {
      if (!mounted) return;
      setState(() => _bannerError = f.message);
    } finally {
      if (mounted) setState(() => _actionBusy = false);
    }
  }

  Future<void> _confirmCancelRenewal(PremiumSubscription sub) async {
    final untilLabel = sub.premiumUntilUtc != null
        ? formatPremiumDate(sub.premiumUntilUtc!)
        : 'the end of your billing month';
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          title: Text(
            'Turn off renewal?',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            "Premium stays until $untilLabel. You won't be charged again.",
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Keep renewal'),
            ),
            ElevatedButton(
              key: const Key('confirm_cancel_renewal_button'),
              style: ElevatedButton.styleFrom(
                backgroundColor: AppColors.oxblood,
                foregroundColor: AppColors.champagne,
              ),
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: const Text('Turn off renewal'),
            ),
          ],
        );
      },
    );

    if (confirmed != true || !mounted) return;
    setState(() {
      _actionBusy = true;
      _bannerError = null;
    });

    try {
      await ref.read(premiumStatusProvider.notifier).cancelRenewal();
      unawaited(ref.read(scanQuotaProvider.notifier).refresh(silent: true));
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Automatic renewal turned off.')),
      );
    } on ConflictFailure catch (f) {
      if (!mounted) return;
      setState(() => _bannerError = f.message);
      await ref.read(premiumStatusProvider.notifier).refresh(silent: true);
    } on ServerFailure {
      if (!mounted) return;
      setState(() {
        _bannerError = 'Could not update renewal right now, try again later.';
      });
    } on AppFailure catch (f) {
      if (!mounted) return;
      setState(() => _bannerError = f.message);
    } finally {
      if (mounted) setState(() => _actionBusy = false);
    }
  }

  void _maybeAutoPollPending(PremiumSubscription sub) {
    if (_autoPollStarted || _overlayState != _CheckoutOverlayState.none) return;
    if (sub.hasPendingCheckout || sub.status == PremiumStatus.pending) {
      _autoPollStarted = true;
      _pollWasNonRenewing = sub.status == PremiumStatus.nonRenewing;
      _pollBaselineUntilUtc = sub.premiumUntilUtc;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) {
          _pollConfirmation();
        }
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final statusAsync = ref.watch(premiumStatusProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('TailorFit Premium')),
      body: switch (_overlayState) {
        _CheckoutOverlayState.confirming => Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                const RingTLoadingView(
                  message: 'Confirming your payment',
                ),
                if (_showPollBailout) ...[
                  const SizedBox(height: 16),
                  TextButton(
                    key: const Key('premium_poll_bailout_button'),
                    onPressed: _cancelPolling,
                    child: Text(
                      "Didn't finish paying?",
                      style: AppTextStyles.label(
                        fontSize: 14,
                        color: AppColors.oxblood,
                      ),
                    ),
                  ),
                ],
              ],
            ),
          ),
        _CheckoutOverlayState.succeeded => _CheckoutOutcomeView(
            key: const Key('premium_welcome_view'),
            icon: Icons.workspace_premium_rounded,
            iconColor: AppColors.gold,
            title: 'Welcome to Premium',
            message:
                'Your subscription is active. You now have unlimited body scans.',
            primaryLabel: 'Continue',
            onPrimary: () {
              setState(() => _overlayState = _CheckoutOverlayState.none);
            },
          ),
        _CheckoutOverlayState.timedOut => _CheckoutOutcomeView(
            key: const Key('premium_timeout_view'),
            icon: Icons.hourglass_top_rounded,
            iconColor: AppColors.oxblood,
            title: 'Still confirming payment',
            message:
                "We're still waiting for Paystack. We'll let you know when it's confirmed.",
            primaryLabel: 'Check again',
            onPrimary: _pollConfirmation,
            secondaryLabel: 'Back to Premium',
            onSecondary: () {
              setState(() => _overlayState = _CheckoutOverlayState.none);
            },
          ),
        _CheckoutOverlayState.failed => _CheckoutOutcomeView(
            key: const Key('premium_failed_view'),
            icon: Icons.error_outline_rounded,
            iconColor: AppColors.error,
            title: "Payment didn't go through",
            message: "Payment didn't go through. You weren't charged.",
            primaryLabel: 'Try again',
            onPrimary: () {
              final current = statusAsync.valueOrNull;
              setState(() => _overlayState = _CheckoutOverlayState.none);
              if (current != null) {
                _startUpgrade(current);
              }
            },
            secondaryLabel: 'Back',
            onSecondary: () {
              setState(() => _overlayState = _CheckoutOverlayState.none);
            },
          ),
        _CheckoutOverlayState.none => statusAsync.when(
            loading: () => const RingTLoadingView(
              message: 'Loading TailorFit Premium...',
            ),
            error: (err, _) => ErrorStateView(
              error: err,
              onRetry: _refresh,
            ),
            data: (sub) {
              _maybeAutoPollPending(sub);
              return RefreshIndicator(
                color: AppColors.oxblood,
                onRefresh: _refresh,
                child: ListView(
                  padding: const EdgeInsets.fromLTRB(20, 20, 20, 32),
                  children: [
                    if (_bannerError != null) ...[
                      ErrorBanner(message: _bannerError!),
                      const SizedBox(height: 16),
                    ],
                    _buildStatusContent(sub),
                  ],
                ),
              );
            },
          ),
      },
    );
  }

  Widget _buildStatusContent(PremiumSubscription sub) {
    if (sub.status == PremiumStatus.pastDue) {
      return _PastDueSection(
        subscription: sub,
        busy: _actionBusy,
        onChangeCard: _openManageCardLink,
      );
    }

    if (sub.status == PremiumStatus.nonRenewing && sub.isPremium) {
      return _NonRenewingSection(
        subscription: sub,
        busy: _actionBusy,
        onUpgradeAgain: sub.available ? () => _startUpgrade(sub) : null,
      );
    }

    if (sub.isPremium || sub.status == PremiumStatus.active) {
      return _ActiveSection(
        subscription: sub,
        busy: _actionBusy,
        onChangeCard: _openManageCardLink,
        onTurnOffRenewal:
            sub.canCancel ? () => _confirmCancelRenewal(sub) : null,
      );
    }

    return _NotPremiumSection(
      subscription: sub,
      busy: _actionBusy,
      onUpgrade: sub.available ? () => _startUpgrade(sub) : null,
    );
  }
}

class _NotPremiumSection extends StatelessWidget {
  final PremiumSubscription subscription;
  final bool busy;
  final VoidCallback? onUpgrade;

  const _NotPremiumSection({
    required this.subscription,
    required this.busy,
    required this.onUpgrade,
  });

  @override
  Widget build(BuildContext context) {
    final formattedPrice = CurrencyFormatter.formatNaira(
      subscription.priceMinor,
    );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          padding: const EdgeInsets.all(22),
          decoration: BoxDecoration(
            color: AppColors.oxblood,
            borderRadius: BorderRadius.circular(18),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  const Icon(
                    Icons.workspace_premium_rounded,
                    color: AppColors.champagne,
                    size: 20,
                  ),
                  const SizedBox(width: 8),
                  Text(
                    'TAILORFIT PREMIUM',
                    style: AppTextStyles.label(
                      fontSize: 11,
                      color: AppColors.champagne,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Text(
                'Unlimited body scans, whenever your fit changes',
                style: AppTextStyles.heading(
                  fontSize: 24,
                  color: AppColors.ivory,
                ),
              ),
              if (subscription.available) ...[
                const SizedBox(height: 12),
                Text(
                  '$formattedPrice / month',
                  style: AppTextStyles.heading(
                    fontSize: 20,
                    color: AppColors.champagne,
                  ),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 18),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(18),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Compare plans',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 12),
                const _BenefitRow(
                  icon: Icons.check_circle_rounded,
                  iconColor: AppColors.gold,
                  title: 'TailorFit Premium',
                  subtitle: 'Unlimited body scans every month',
                ),
                const Divider(height: 22, color: AppColors.border),
                _BenefitRow(
                  icon: Icons.straighten_rounded,
                  iconColor: AppColors.muted,
                  title: 'Free plan',
                  subtitle:
                      '${subscription.freeScansPerMonth} free scans a month (manual measurements are always free)',
                ),
              ],
            ),
          ),
        ),
        const SizedBox(height: 20),
        if (!subscription.available)
          const EmptyStateView(
            icon: Icons.workspace_premium_outlined,
            title: 'Premium not available yet',
            message:
                'TailorFit Premium is not on sale right now. Free monthly scans and manual measurements remain available.',
          )
        else ...[
          SizedBox(
            height: 52,
            child: ElevatedButton(
              key: const Key('premium_upgrade_button'),
              onPressed: busy ? null : onUpgrade,
              style: ElevatedButton.styleFrom(
                backgroundColor: AppColors.gold,
                foregroundColor: AppColors.card,
                disabledBackgroundColor: AppColors.gold.withValues(alpha: 0.5),
                elevation: 0,
                shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(12),
                ),
              ),
              child: busy
                  ? const SizedBox(
                      height: 20,
                      width: 20,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: AppColors.card,
                      ),
                    )
                  : Text(
                      'Upgrade for $formattedPrice a month',
                      style: AppTextStyles.label(
                        fontSize: 15,
                        color: AppColors.card,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
            ),
          ),
          const SizedBox(height: 12),
          Text(
            'Renews monthly until you cancel. Cancel any time; Premium stays until the end of the month you paid for.',
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            textAlign: TextAlign.center,
          ),
        ],
      ],
    );
  }
}

class _ActiveSection extends StatelessWidget {
  final PremiumSubscription subscription;
  final bool busy;
  final VoidCallback onChangeCard;
  final VoidCallback? onTurnOffRenewal;

  const _ActiveSection({
    required this.subscription,
    required this.busy,
    required this.onChangeCard,
    required this.onTurnOffRenewal,
  });

  @override
  Widget build(BuildContext context) {
    final untilText = subscription.premiumUntilUtc != null
        ? 'Premium until ${formatPremiumDate(subscription.premiumUntilUtc!)}'
        : 'Premium is active';
    final renewsText = subscription.renewsAtUtc != null
        ? 'Renews on ${formatPremiumDate(subscription.renewsAtUtc!)}'
        : null;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          padding: const EdgeInsets.all(22),
          decoration: BoxDecoration(
            color: AppColors.oxblood,
            borderRadius: BorderRadius.circular(18),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  const Icon(
                    Icons.workspace_premium_rounded,
                    color: AppColors.champagne,
                    size: 20,
                  ),
                  const SizedBox(width: 8),
                  Text(
                    'ACTIVE MEMBERSHIP',
                    style: AppTextStyles.label(
                      fontSize: 11,
                      color: AppColors.champagne,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Text(
                'TailorFit Premium',
                style: AppTextStyles.heading(
                  fontSize: 24,
                  color: AppColors.ivory,
                ),
              ),
              const SizedBox(height: 8),
              Text(
                untilText,
                style: AppTextStyles.body(
                  fontSize: 14,
                  color: AppColors.champagne,
                  fontWeight: FontWeight.w600,
                ),
              ),
              if (renewsText != null) ...[
                const SizedBox(height: 4),
                Text(
                  renewsText,
                  style: AppTextStyles.body(
                    fontSize: 13.5,
                    color: AppColors.ivory.withValues(alpha: 0.9),
                  ),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 18),
        const Card(
          child: Padding(
            padding: EdgeInsets.all(18),
            child: _BenefitRow(
              icon: Icons.check_circle_rounded,
              iconColor: AppColors.success,
              title: 'Unlimited body scans',
              subtitle: 'Your monthly scan limit is lifted while Premium is active.',
            ),
          ),
        ),
        const SizedBox(height: 20),
        TailorFitPrimaryButton(
          key: const Key('premium_change_card_button'),
          label: 'Change card',
          isLoading: busy,
          onPressed: onChangeCard,
        ),
        if (onTurnOffRenewal != null) ...[
          const SizedBox(height: 10),
          TextButton(
            key: const Key('premium_turn_off_renewal_button'),
            onPressed: busy ? null : onTurnOffRenewal,
            child: Text(
              'Turn off renewal',
              style: AppTextStyles.label(
                fontSize: 14,
                color: AppColors.error,
              ),
            ),
          ),
        ],
      ],
    );
  }
}

class _NonRenewingSection extends StatelessWidget {
  final PremiumSubscription subscription;
  final bool busy;
  final VoidCallback? onUpgradeAgain;

  const _NonRenewingSection({
    required this.subscription,
    required this.busy,
    required this.onUpgradeAgain,
  });

  @override
  Widget build(BuildContext context) {
    final untilDate = subscription.premiumUntilUtc != null
        ? formatPremiumDate(subscription.premiumUntilUtc!)
        : 'the end of your billing month';

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          padding: const EdgeInsets.all(22),
          decoration: BoxDecoration(
            color: AppColors.oxblood,
            borderRadius: BorderRadius.circular(18),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  const Icon(
                    Icons.workspace_premium_rounded,
                    color: AppColors.champagne,
                    size: 20,
                  ),
                  const SizedBox(width: 8),
                  Text(
                    'RENEWAL OFF',
                    style: AppTextStyles.label(
                      fontSize: 11,
                      color: AppColors.champagne,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Text(
                'TailorFit Premium',
                style: AppTextStyles.heading(
                  fontSize: 24,
                  color: AppColors.ivory,
                ),
              ),
              const SizedBox(height: 8),
              Text(
                "Premium until $untilDate, then you'll be back on free scans",
                style: AppTextStyles.body(
                  fontSize: 14,
                  color: AppColors.ivory.withValues(alpha: 0.92),
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        if (onUpgradeAgain != null)
          SizedBox(
            height: 52,
            child: ElevatedButton(
              key: const Key('premium_upgrade_again_button'),
              onPressed: busy ? null : onUpgradeAgain,
              style: ElevatedButton.styleFrom(
                backgroundColor: AppColors.gold,
                foregroundColor: AppColors.card,
                elevation: 0,
                shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(12),
                ),
              ),
              child: Text(
                'Upgrade again',
                style: AppTextStyles.label(
                  fontSize: 15,
                  color: AppColors.card,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          ),
      ],
    );
  }
}

class _PastDueSection extends StatelessWidget {
  final PremiumSubscription subscription;
  final bool busy;
  final VoidCallback onChangeCard;

  const _PastDueSection({
    required this.subscription,
    required this.busy,
    required this.onChangeCard,
  });

  @override
  Widget build(BuildContext context) {
    final untilText = subscription.premiumUntilUtc != null
        ? 'Grace period until ${formatPremiumDate(subscription.premiumUntilUtc!)}.'
        : null;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          key: const Key('premium_past_due_banner'),
          padding: const EdgeInsets.all(16),
          decoration: BoxDecoration(
            color: AppColors.errorSurface,
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: AppColors.error.withValues(alpha: 0.35)),
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(
                Icons.warning_amber_rounded,
                color: AppColors.error,
                size: 22,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      "We couldn't renew Premium. Update your card to keep it.",
                      style: AppTextStyles.body(
                        fontSize: 14,
                        color: AppColors.error,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                    if (untilText != null) ...[
                      const SizedBox(height: 4),
                      Text(
                        untilText,
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.ink,
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        TailorFitPrimaryButton(
          key: const Key('premium_past_due_change_card_button'),
          label: 'Change card',
          isLoading: busy,
          onPressed: onChangeCard,
        ),
      ],
    );
  }
}

class _BenefitRow extends StatelessWidget {
  final IconData icon;
  final Color iconColor;
  final String title;
  final String subtitle;

  const _BenefitRow({
    required this.icon,
    required this.iconColor,
    required this.title,
    required this.subtitle,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(icon, color: iconColor, size: 22),
        const SizedBox(width: 12),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                title,
                style: AppTextStyles.label(
                  fontSize: 14.5,
                  color: AppColors.ink,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                subtitle,
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.muted,
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _CheckoutOutcomeView extends StatelessWidget {
  final IconData icon;
  final Color iconColor;
  final String title;
  final String message;
  final String primaryLabel;
  final VoidCallback onPrimary;
  final String? secondaryLabel;
  final VoidCallback? onSecondary;

  const _CheckoutOutcomeView({
    super.key,
    required this.icon,
    required this.iconColor,
    required this.title,
    required this.message,
    required this.primaryLabel,
    required this.onPrimary,
    this.secondaryLabel,
    this.onSecondary,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Card(
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Icon(icon, size: 48, color: iconColor),
                const SizedBox(height: 16),
                Text(
                  title,
                  style: AppTextStyles.heading(fontSize: 22),
                  textAlign: TextAlign.center,
                ),
                const SizedBox(height: 8),
                Text(
                  message,
                  style: AppTextStyles.body(
                    fontSize: 14,
                    color: AppColors.muted,
                  ),
                  textAlign: TextAlign.center,
                ),
                const SizedBox(height: 22),
                TailorFitPrimaryButton(
                  label: primaryLabel,
                  onPressed: onPrimary,
                ),
                if (secondaryLabel != null && onSecondary != null) ...[
                  const SizedBox(height: 10),
                  TailorFitOutlinedButton(
                    label: secondaryLabel!,
                    onPressed: onSecondary,
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}
