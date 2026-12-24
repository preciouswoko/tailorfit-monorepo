import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/fingerprint_reminder_card.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../popups/presentation/widgets/promo_banner_carousel.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/services/rider_location_service.dart';
import '../state/rider_offers_provider.dart';
import '../state/rider_profile_provider.dart';
import '../state/rider_trips_provider.dart';
import '../widgets/goods_to_pass_on_card.dart';
import '../widgets/rider_offer_card.dart';

/// Rider Trips tab: large Online/Offline switch, live job offers with
/// 30-second countdown, and Active / Completed / Cancelled trip lists.
class RiderTripsPage extends ConsumerStatefulWidget {
  const RiderTripsPage({super.key});

  @override
  ConsumerState<RiderTripsPage> createState() => _RiderTripsPageState();
}

class _RiderTripsPageState extends ConsumerState<RiderTripsPage> {
  final ScrollController _scrollController = ScrollController();
  String? _locationDeniedMessage;

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final pos = _scrollController.position;
    if (pos.pixels >= pos.maxScrollExtent - 240) {
      ref.read(riderTripsListControllerProvider.notifier).loadMore();
    }
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  Future<void> _toggleOnline(bool nextOnline) async {
    setState(() => _locationDeniedMessage = null);
    final profileController = ref.read(riderProfileControllerProvider.notifier);

    if (!nextOnline) {
      if (ref.read(riderTripsListControllerProvider).hasActiveTrip) {
        await showDialog<void>(
          context: context,
          builder: (ctx) => AlertDialog(
            title: Text(
              'Active trip in progress',
              style: AppTextStyles.heading(fontSize: 20),
            ),
            content: Text(
              'Finish your active trip before going offline so live tracking and handovers stay active.',
              style: AppTextStyles.body(fontSize: 14),
            ),
            actions: [
              FilledButton(
                key: const Key('rider_active_trip_offline_ok_button'),
                style: FilledButton.styleFrom(
                  backgroundColor: AppColors.oxblood,
                  foregroundColor: AppColors.champagne,
                ),
                onPressed: () => Navigator.of(ctx).pop(),
                child: const Text('OK'),
              ),
            ],
          ),
        );
        return;
      }
      try {
        await profileController.goOffline();
      } on AppFailure catch (failure) {
        if (!mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(failure.message)),
        );
      }
      return;
    }

    final profileState = ref.read(riderProfileControllerProvider);
    if (profileState.hasLoaded && profileState.profile == null) {
      profileController.setOnlineConflictMessage(
        'Complete your rider profile and vehicle details before going online.',
      );
      return;
    }

    // Going online requires location permission with a clear rationale first.
    final locationService = ref.read(riderLocationServiceProvider);
    var perm = await locationService.checkPermission();
    if (!mounted) return;

    if (perm != RiderLocationPermissionState.granted) {
      if (perm == RiderLocationPermissionState.serviceDisabled) {
        setState(() {
          _locationDeniedMessage =
              'Turn on device location services so TailorFit can match you with nearby delivery jobs.';
        });
        return;
      }

      final allow = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            'Allow location to go online',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            'TailorFit shares your location every 10 seconds while you are online or on a trip so dispatch can send nearby jobs and customers can see live arrival times.',
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(false),
              child: const Text('Not now'),
            ),
            FilledButton(
              key: const Key('rider_confirm_location_rationale_button'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.oxblood,
                foregroundColor: AppColors.champagne,
              ),
              onPressed: () => Navigator.of(ctx).pop(true),
              child: const Text('Continue'),
            ),
          ],
        ),
      );
      if (allow != true || !mounted) return;
      perm = await locationService.requestPermission();
      if (!mounted) return;
      if (perm != RiderLocationPermissionState.granted) {
        setState(() {
          _locationDeniedMessage =
              'Location permission was refused. You cannot go online without sharing your location for dispatch.';
        });
        return;
      }
    }

    try {
      await profileController.goOnline();
    } on ConflictFailure {
      // Handled inline in state.onlineConflictMessage with action button.
    } on NotFoundFailure {
      // Handled inline in state.onlineConflictMessage with profile setup action.
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _acceptOffer(RiderTripOffer offer) async {
    try {
      final trip = await ref
          .read(riderOffersControllerProvider.notifier)
          .acceptOffer(offer.offerId);
      if (!mounted) return;
      await ref
          .read(riderTripsListControllerProvider.notifier)
          .loadGroup(RiderTripGroup.active, silent: true);
      if (!mounted) return;
      final targetTripId = trip?.tripId ?? offer.tripId;
      await context.push('/rider/trips/$targetTripId', extra: trip);
      if (!mounted) return;
      await ref
          .read(riderTripsListControllerProvider.notifier)
          .refresh(silent: true);
    } on ConflictFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _declineOffer(RiderTripOffer offer) async {
    try {
      await ref
          .read(riderOffersControllerProvider.notifier)
          .declineOffer(offer.offerId);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _openTrip(RiderTrip trip) async {
    await context.push('/rider/trips/${trip.tripId}');
    if (!mounted) return;
    await ref
        .read(riderTripsListControllerProvider.notifier)
        .refresh(silent: true);
  }

  (String label, String route) _conflictActionForMessage(String message) {
    final lower = message.toLowerCase();
    if (lower.contains('guarantor') || lower.contains('due diligence')) {
      return ('Manage guarantors', '/profile/guarantors');
    }
    if (lower.contains('next of kin')) {
      return ('Update next of kin', '/profile/next-of-kin');
    }
    if (lower.contains('rider profile') || lower.contains('vehicle')) {
      return ('Set up rider profile', '/rider/onboarding');
    }
    return ('Review rider profile', '/rider/onboarding');
  }

  @override
  Widget build(BuildContext context) {
    final profileState = ref.watch(riderProfileControllerProvider);
    final offersState = ref.watch(riderOffersControllerProvider);
    final tripsState = ref.watch(riderTripsListControllerProvider);
    final tripsController = ref.read(riderTripsListControllerProvider.notifier);
    final liveOffers = offersState.liveOffers;
    final goodsToPassOn =
        ref.watch(riderGoodsToPassOnProvider).valueOrNull ?? const [];

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () async {
        await ref
            .read(riderProfileControllerProvider.notifier)
            .load(silent: true);
        if (ref.read(riderProfileControllerProvider).isOnline) {
          await ref.read(riderOffersControllerProvider.notifier).refreshNow();
        }
        ref.invalidate(riderGoodsToPassOnProvider);
        await tripsController.refresh(silent: true);
      },
      child: ListView(
        controller: _scrollController,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 28),
        children: [
          const PromoBannerCarousel(
            role: 'Rider',
            padding: EdgeInsets.only(bottom: 12),
          ),
          _OnlineSwitchCard(
            isOnline: profileState.isOnline,
            isBusy: profileState.isTogglingOnline,
            onChanged: _toggleOnline,
          ),
          if (_locationDeniedMessage != null) ...[
            const SizedBox(height: 10),
            _InlineAlertCard(
              key: const Key('rider_location_denied_banner'),
              message: _locationDeniedMessage!,
            ),
          ],
          if (profileState.onlineConflictMessage != null) ...[
            const SizedBox(height: 10),
            Builder(
              builder: (_) {
                final msg = profileState.onlineConflictMessage!;
                final (label, route) = _conflictActionForMessage(msg);
                return _InlineAlertCard(
                  key: const Key('rider_online_conflict_banner'),
                  message: msg,
                  actionLabel: label,
                  actionKey: const Key('rider_online_conflict_action_button'),
                  onAction: () => context.push(route),
                );
              },
            ),
          ],
          if (profileState.forcedOfflineMessage != null) ...[
            const SizedBox(height: 10),
            _InlineAlertCard(
              key: const Key('rider_forced_offline_banner'),
              message: profileState.forcedOfflineMessage!,
            ),
          ],
          if (offersState.bannerMessage != null) ...[
            const SizedBox(height: 10),
            _InlineAlertCard(
              key: const Key('rider_offer_banner'),
              message: offersState.bannerMessage!,
            ),
          ],
          if (liveOffers.isNotEmpty) ...[
            const SizedBox(height: 16),
            Text(
              'Incoming job offers',
              style: AppTextStyles.heading(fontSize: 19),
            ),
            const SizedBox(height: 10),
            for (final offer in liveOffers) ...[
              RiderOfferCard(
                offer: offer,
                nowUtc: offersState.nowUtc,
                isBusy: offersState.busyOfferIds.contains(offer.offerId),
                highlighted: offersState.highlightedTripId == offer.tripId,
                onAccept: () => _acceptOffer(offer),
                onDecline: () => _declineOffer(offer),
              ),
              const SizedBox(height: 12),
            ],
          ],
          for (final goods in goodsToPassOn) ...[
            const SizedBox(height: 14),
            GoodsToPassOnCard(goods: goods),
          ],
          // Below the job offers, which riders have seconds to answer.
          const FingerprintReminderCard(padding: EdgeInsets.only(top: 14)),
          const SizedBox(height: 14),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                for (final group in RiderTripGroup.values) ...[
                  ChoiceChip(
                    key: Key('rider_trips_segment_${group.apiValue}'),
                    selected: tripsState.activeGroup == group,
                    onSelected: (_) => tripsController.selectGroup(group),
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    side: BorderSide(
                      color: tripsState.activeGroup == group
                          ? AppColors.oxblood
                          : AppColors.border,
                    ),
                    label: Text(
                      group.label,
                      style: AppTextStyles.label(
                        color: tripsState.activeGroup == group
                            ? AppColors.ivory
                            : AppColors.ink,
                        fontSize: 13,
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                ],
              ],
            ),
          ),
          const SizedBox(height: 12),
          _buildTripsBody(tripsState, tripsController),
        ],
      ),
    );
  }

  Widget _buildTripsBody(
    RiderTripsListState state,
    RiderTripsListController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.refresh(),
      );
    }
    if (!state.hasLoaded && state.isLoading) {
      return const SizedBox(
        height: 180,
        child: RingTLoadingView(message: 'Loading trips...'),
      );
    }

    final items = state.visibleItems;
    if (items.isEmpty) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 32),
        child: EmptyStateView(
          icon: Icons.local_shipping_outlined,
          title: switch (state.activeGroup) {
            RiderTripGroup.active => 'No active trips',
            RiderTripGroup.completed => 'No completed trips yet',
            RiderTripGroup.cancelled => 'No cancelled trips',
          },
          message: switch (state.activeGroup) {
            RiderTripGroup.active =>
              'Go online above to receive nearby fabric pickup and garment delivery offers.',
            RiderTripGroup.completed =>
              'Trips you have handed over will appear here.',
            RiderTripGroup.cancelled =>
              'Cancelled or reassigned trips appear here.',
          },
        ),
      );
    }

    return Column(
      children: [
        for (final trip in items) ...[
          _RiderTripRowCard(
            trip: trip,
            onTap: () => _openTrip(trip),
          ),
          const SizedBox(height: 10),
        ],
        if (state.isLoadingMore)
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 12),
            child: SizedBox(
              width: 36,
              height: 36,
              child: RingTLoadingView(),
            ),
          ),
      ],
    );
  }
}

class _OnlineSwitchCard extends StatelessWidget {
  final bool isOnline;
  final bool isBusy;
  final ValueChanged<bool> onChanged;

  const _OnlineSwitchCard({
    required this.isOnline,
    required this.isBusy,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('rider_online_card'),
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
      decoration: BoxDecoration(
        color: isOnline ? AppColors.oxblood : AppColors.card,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(
          color: isOnline ? AppColors.oxblood : AppColors.border,
        ),
      ),
      child: Row(
        children: [
          Icon(
            isOnline ? Icons.wifi_tethering_rounded : Icons.power_settings_new,
            size: 28,
            color: isOnline ? AppColors.champagne : AppColors.muted,
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  isOnline ? 'You are Online' : 'You are Offline',
                  style: AppTextStyles.heading(
                    fontSize: 19,
                    color: isOnline ? AppColors.ivory : AppColors.ink,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  isOnline
                      ? 'Sharing location every 10s for nearby job offers.'
                      : 'Switch on to receive nearby fabric and garment trips.',
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: isOnline ? AppColors.champagne : AppColors.muted,
                  ),
                ),
              ],
            ),
          ),
          Switch(
            key: const Key('rider_online_switch'),
            value: isOnline,
            activeThumbColor: AppColors.champagne,
            activeTrackColor: AppColors.gold,
            onChanged: isBusy ? null : onChanged,
          ),
        ],
      ),
    );
  }
}

class _InlineAlertCard extends StatelessWidget {
  final String message;
  final String? actionLabel;
  final Key? actionKey;
  final VoidCallback? onAction;

  const _InlineAlertCard({
    super.key,
    required this.message,
    this.actionLabel,
    this.actionKey,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.errorSurface,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.error.withValues(alpha: 0.45)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.info_outline, size: 18, color: AppColors.error),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  message,
                  style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
                ),
              ),
            ],
          ),
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: 10),
            OutlinedButton(
              key: actionKey,
              style: OutlinedButton.styleFrom(
                foregroundColor: AppColors.oxblood,
                side: const BorderSide(color: AppColors.oxblood),
              ),
              onPressed: onAction,
              child: Text(actionLabel!),
            ),
          ],
        ],
      ),
    );
  }
}

class _RiderTripRowCard extends StatelessWidget {
  final RiderTrip trip;
  final VoidCallback onTap;

  const _RiderTripRowCard({
    required this.trip,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final timestamp =
        trip.completedAtUtc ?? trip.cancelledAtUtc ?? trip.assignedAtUtc;
    final timeLabel = trip.completedAtUtc != null
        ? 'Completed ${_formatDateTime(timestamp.toLocal())}'
        : trip.cancelledAtUtc != null
            ? 'Cancelled ${_formatDateTime(timestamp.toLocal())}'
            : 'Assigned ${_formatDateTime(timestamp.toLocal())}';
    final km = (trip.distanceMeters / 1000).toStringAsFixed(1);

    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('rider_trip_row_${trip.tripId}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 9,
                      vertical: 3,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.35),
                      borderRadius: BorderRadius.circular(16),
                    ),
                    child: Text(
                      trip.riderKindLabel,
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.oxblood,
                      ),
                    ),
                  ),
                  const Spacer(),
                  Text(
                    CurrencyFormatter.formatNaira(trip.riderPayMinor),
                    style: AppTextStyles.label(
                      fontSize: 15.5,
                      color: AppColors.oxblood,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Text(
                '${trip.fromArea} → ${trip.toArea}',
                style: AppTextStyles.heading(fontSize: 17),
              ),
              const SizedBox(height: 6),
              Text(
                '$km km • $timeLabel',
                style:
                    AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

String _formatDateTime(DateTime date) {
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
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${date.day} ${months[date.month - 1]}, $hh:$mm';
}
