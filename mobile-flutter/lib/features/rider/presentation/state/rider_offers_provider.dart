import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../auth/domain/entities/user_role.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/repositories/rider_repository.dart';
import 'rider_profile_provider.dart';

final riderOfferPollIntervalProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 3);
});

typedef RiderOfferAlertCallback = Future<void> Function();

final riderOfferAlertCallbackProvider =
    Provider<RiderOfferAlertCallback>((ref) {
  return () async {
    try {
      await SystemSound.play(SystemSoundType.alert);
      await HapticFeedback.heavyImpact();
    } catch (_) {
      // Haptics/sound may not be supported on desktop test runners.
    }
  };
});

class RiderOffersState {
  final List<RiderTripOffer> offers;
  final Set<String> busyOfferIds;
  final String? highlightedTripId;
  final DateTime nowUtc;
  final String? bannerMessage;
  final Object? error;

  RiderOffersState({
    this.offers = const [],
    this.busyOfferIds = const {},
    this.highlightedTripId,
    DateTime? nowUtc,
    this.bannerMessage,
    this.error,
  }) : nowUtc = nowUtc ?? DateTime.now().toUtc();

  List<RiderTripOffer> get liveOffers =>
      offers.where((o) => !o.isExpiredAt(nowUtc)).toList();

  RiderOffersState copyWith({
    List<RiderTripOffer>? offers,
    Set<String>? busyOfferIds,
    String? highlightedTripId,
    bool clearHighlight = false,
    DateTime? nowUtc,
    String? bannerMessage,
    bool clearBannerMessage = false,
    Object? error,
    bool clearError = false,
  }) {
    return RiderOffersState(
      offers: offers ?? this.offers,
      busyOfferIds: busyOfferIds ?? this.busyOfferIds,
      highlightedTripId:
          clearHighlight ? null : (highlightedTripId ?? this.highlightedTripId),
      nowUtc: nowUtc ?? this.nowUtc,
      bannerMessage:
          clearBannerMessage ? null : (bannerMessage ?? this.bannerMessage),
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class RiderOffersController extends StateNotifier<RiderOffersState> {
  final RiderRepository _repository;
  final Duration _pollInterval;
  final RiderOfferAlertCallback _onNewOfferAlert;

  Timer? _pollTimer;
  Timer? _countdownTimer;
  bool _isOnline = false;
  bool _inFlight = false;
  final Set<String> _knownOfferIds = <String>{};

  RiderOffersController({
    required RiderRepository repository,
    required Duration pollInterval,
    required RiderOfferAlertCallback onNewOfferAlert,
  })  : _repository = repository,
        _pollInterval = pollInterval,
        _onNewOfferAlert = onNewOfferAlert,
        super(RiderOffersState());

  void setOnline(bool online) {
    if (_isOnline == online) return;
    _isOnline = online;
    if (online) {
      unawaited(refreshNow());
      _pollTimer ??= Timer.periodic(
        _pollInterval,
        (_) => unawaited(refreshNow()),
      );
    } else {
      _pollTimer?.cancel();
      _pollTimer = null;
      _stopCountdown();
      _knownOfferIds.clear();
      state = state.copyWith(
        offers: const [],
        clearError: true,
        clearHighlight: true,
      );
    }
  }

  void highlightTrip(String? tripId) {
    final trimmed = tripId?.trim();
    state = state.copyWith(
      highlightedTripId:
          (trimmed != null && trimmed.isNotEmpty) ? trimmed : null,
      clearHighlight: trimmed == null || trimmed.isEmpty,
    );
  }

  void clearBannerMessage() {
    state = state.copyWith(clearBannerMessage: true);
  }

  Future<void> refreshNow({String? highlightTripId}) async {
    if (highlightTripId != null && highlightTripId.trim().isNotEmpty) {
      highlightTrip(highlightTripId);
    }
    if (_inFlight || !mounted) return;
    _inFlight = true;
    try {
      final fetched = await _repository.listOffers();
      if (!mounted) return;
      final now = DateTime.now().toUtc();
      final live = fetched.where((o) => !o.isExpiredAt(now)).toList();

      var hasNewOffer = false;
      for (final offer in live) {
        if (_knownOfferIds.add(offer.offerId)) {
          hasNewOffer = true;
        }
      }

      state = state.copyWith(
        offers: live,
        nowUtc: now,
        clearError: true,
      );
      _syncCountdown();
      if (hasNewOffer) {
        unawaited(_onNewOfferAlert());
      }
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(error: error);
    } finally {
      _inFlight = false;
    }
  }

  Future<RiderTrip?> acceptOffer(String offerId) async {
    if (state.busyOfferIds.contains(offerId)) return null;
    state = state.copyWith(
      busyOfferIds: {...state.busyOfferIds, offerId},
      clearBannerMessage: true,
    );
    try {
      final answer = await _repository.acceptOffer(offerId);
      if (!mounted) return answer.trip;
      _dropOffer(offerId);
      return answer.trip;
    } on ConflictFailure catch (failure) {
      if (mounted) {
        _dropOffer(offerId, bannerMessage: failure.message);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        final nextBusy = Set<String>.from(state.busyOfferIds)..remove(offerId);
        state = state.copyWith(busyOfferIds: nextBusy);
      }
      rethrow;
    }
  }

  Future<void> declineOffer(String offerId) async {
    if (state.busyOfferIds.contains(offerId)) return;
    state = state.copyWith(
      busyOfferIds: {...state.busyOfferIds, offerId},
      clearBannerMessage: true,
    );
    try {
      await _repository.declineOffer(offerId);
      if (!mounted) return;
      _dropOffer(offerId);
    } on ConflictFailure catch (failure) {
      if (mounted) {
        _dropOffer(offerId, bannerMessage: failure.message);
      }
    } catch (_) {
      if (mounted) {
        final nextBusy = Set<String>.from(state.busyOfferIds)..remove(offerId);
        state = state.copyWith(busyOfferIds: nextBusy);
      }
      rethrow;
    }
  }

  void _dropOffer(String offerId, {String? bannerMessage}) {
    final remaining =
        state.offers.where((offer) => offer.offerId != offerId).toList();
    final nextBusy = Set<String>.from(state.busyOfferIds)..remove(offerId);
    state = state.copyWith(
      offers: remaining,
      busyOfferIds: nextBusy,
      bannerMessage: bannerMessage,
      clearBannerMessage: bannerMessage == null,
    );
    _syncCountdown();
  }

  void _syncCountdown() {
    if (state.liveOffers.isEmpty) {
      _stopCountdown();
      return;
    }
    _countdownTimer ??= Timer.periodic(const Duration(seconds: 1), (_) {
      if (!mounted) return;
      final now = DateTime.now().toUtc();
      final live = state.offers.where((o) => !o.isExpiredAt(now)).toList();
      state = state.copyWith(offers: live, nowUtc: now);
      if (live.isEmpty) {
        _stopCountdown();
      }
    });
  }

  void _stopCountdown() {
    _countdownTimer?.cancel();
    _countdownTimer = null;
  }

  @override
  void dispose() {
    _pollTimer?.cancel();
    _stopCountdown();
    super.dispose();
  }
}

final riderOffersControllerProvider =
    StateNotifierProvider<RiderOffersController, RiderOffersState>((ref) {
  final controller = RiderOffersController(
    repository: ref.watch(riderRepositoryProvider),
    pollInterval: ref.watch(riderOfferPollIntervalProvider),
    onNewOfferAlert: ref.watch(riderOfferAlertCallbackProvider),
  );

  void syncOnlineState() {
    final auth = ref.read(authControllerProvider);
    final profile = ref.read(riderProfileControllerProvider);
    final blockedByAuth = auth.status == AuthStatus.unauthenticated ||
        auth.status == AuthStatus.challengeRequired ||
        (auth.session != null && auth.session!.role != UserRole.rider);
    controller.setOnline(!blockedByAuth && profile.isOnline);
  }

  ref.listen<AuthState>(
    authControllerProvider,
    (_, __) => syncOnlineState(),
  );
  ref.listen<RiderProfileState>(
    riderProfileControllerProvider,
    (_, __) => syncOnlineState(),
  );
  syncOnlineState();
  return controller;
});
