import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/config/app_config.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/services/realtime_notification_service.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../notifications/presentation/state/notifications_realtime.dart';
import '../../../tailor_orders/data/models/tailor_order_models.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../data/datasources/customer_orders_remote_datasource.dart';
import '../../data/repositories/customer_orders_repository_impl.dart';
import '../../domain/entities/payment_entities.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import '../../../../shared/widgets/paystack_webview_page.dart';

final customerOrdersRepositoryProvider =
    Provider<CustomerOrdersRepository>((ref) {
  return CustomerOrdersRepositoryImpl(
    CustomerOrdersRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final paymentPollIntervalProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 2);
});

final paymentPollMaxDurationProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 60);
});

final customerTrackingPollIntervalProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 30);
});

typedef PaystackCheckoutLauncher = Future<void> Function(
  BuildContext context, {
  required String authorizationUrl,
  required String callbackUrl,
});

final paystackCheckoutLauncherProvider =
    Provider<PaystackCheckoutLauncher>((ref) {
  return (
    BuildContext context, {
    required String authorizationUrl,
    required String callbackUrl,
  }) async {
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

enum PaymentUiPhase {
  idle,
  starting,
  confirming,
  succeeded,
  failed,
  timedOut,
}

class CustomerOrderDetailState {
  final CustomerOrderDetail? detail;
  final OrderTimeline? timeline;
  final OrderTracking? tracking;
  final bool isLoading;
  final bool isSubmittingCancel;
  final bool isSubmittingAction;
  final Object? error;

  final PaymentUiPhase paymentPhase;
  final String? activePaymentReference;
  final String? paymentMessage;

  const CustomerOrderDetailState({
    this.detail,
    this.timeline,
    this.tracking,
    this.isLoading = true,
    this.isSubmittingCancel = false,
    this.isSubmittingAction = false,
    this.error,
    this.paymentPhase = PaymentUiPhase.idle,
    this.activePaymentReference,
    this.paymentMessage,
  });

  bool get isPaymentBusy =>
      paymentPhase == PaymentUiPhase.starting ||
      paymentPhase == PaymentUiPhase.confirming;

  bool get isActionBusy => isSubmittingCancel || isSubmittingAction;

  CustomerOrderDetailState copyWith({
    CustomerOrderDetail? detail,
    OrderTimeline? timeline,
    OrderTracking? tracking,
    bool? isLoading,
    bool? isSubmittingCancel,
    bool? isSubmittingAction,
    Object? error,
    bool clearError = false,
    PaymentUiPhase? paymentPhase,
    String? activePaymentReference,
    bool clearPaymentReference = false,
    String? paymentMessage,
    bool clearPaymentMessage = false,
  }) {
    return CustomerOrderDetailState(
      detail: detail ?? this.detail,
      timeline: timeline ?? this.timeline,
      tracking: tracking ?? this.tracking,
      isLoading: isLoading ?? this.isLoading,
      isSubmittingCancel: isSubmittingCancel ?? this.isSubmittingCancel,
      isSubmittingAction: isSubmittingAction ?? this.isSubmittingAction,
      error: clearError ? null : (error ?? this.error),
      paymentPhase: paymentPhase ?? this.paymentPhase,
      activePaymentReference: clearPaymentReference
          ? null
          : (activePaymentReference ?? this.activePaymentReference),
      paymentMessage:
          clearPaymentMessage ? null : (paymentMessage ?? this.paymentMessage),
    );
  }
}

class CustomerOrderDetailController
    extends StateNotifier<CustomerOrderDetailState> {
  static const String paymentSucceededMessage =
      "Payment received. We're holding it safely until you have your garment.";
  static const String paymentTimedOutMessage =
      "We're still waiting for Paystack. We'll notify you when it's confirmed.";
  static const Duration defaultTrackingPollInterval = Duration(seconds: 30);

  final String orderId;
  final CustomerOrdersRepository _repository;
  final RealtimeNotificationService _realtime;
  final Duration _pollInterval;
  final Duration _pollMaxDuration;
  final Duration _trackingPollInterval;
  final AppConfig _appConfig;

  StreamSubscription<Map<String, dynamic>>? _tripLocationSub;
  Timer? _trackingTimer;
  bool _disposed = false;

  CustomerOrderDetailController({
    required this.orderId,
    required CustomerOrdersRepository repository,
    required RealtimeNotificationService realtime,
    required Duration pollInterval,
    required Duration pollMaxDuration,
    Duration trackingPollInterval = defaultTrackingPollInterval,
    required AppConfig appConfig,
  })  : _repository = repository,
        _realtime = realtime,
        _pollInterval = pollInterval,
        _pollMaxDuration = pollMaxDuration,
        _trackingPollInterval = trackingPollInterval,
        _appConfig = appConfig,
        super(const CustomerOrderDetailState()) {
    unawaited(load());
  }

  String get paymentCallbackUrl => _appConfig.paymentCallbackUrl;

  bool get _isTerminalOrder {
    final status = state.detail?.status;
    if (status == OrderStatus.completed) return true;
    if (status == OrderStatus.cancelled) {
      final exceptions = state.detail?.exceptions;
      return exceptions?.cancelledForLateTailor != true &&
          exceptions?.fabricReturn == null;
    }
    return false;
  }

  bool get _shouldPollTracking {
    if (state.detail?.deliveryMethod != DeliveryMethod.delivery) return false;
    if (_isTerminalOrder) return false;
    final tracking = state.tracking;
    if (tracking?.hasActiveTrip == true) return true;
    final effectiveStatus =
        OrderStatus.tryFromApi(tracking?.orderStatus) ?? state.detail?.status;
    return effectiveStatus == OrderStatus.materialPickup ||
        effectiveStatus == OrderStatus.readyForPickup ||
        effectiveStatus == OrderStatus.outForDelivery ||
        effectiveStatus == OrderStatus.rework;
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final results = await Future.wait<Object>([
        _repository.getOrderDetail(orderId),
        _repository.getOrderTimeline(orderId),
      ]);
      if (_disposed || !mounted) return;
      final detail = results[0] as CustomerOrderDetail;
      final timeline = results[1] as OrderTimeline;
      state = state.copyWith(
        detail: detail.withTimeline(timeline),
        timeline: timeline,
        isLoading: false,
        clearError: true,
      );

      if (detail.deliveryMethod == DeliveryMethod.delivery &&
          !_isTerminalOrder) {
        _ensureRealtimeBound();
        await refreshTracking();
      } else {
        _stopLiveTracking();
      }
    } catch (error) {
      if (_disposed || !mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  void _ensureRealtimeBound() {
    _tripLocationSub ??= _realtime.onEvent('TripLocation').listen((payload) {
      if (_disposed || !mounted) return;
      final event = TailorOrderModels.parseTripLocationEvent(payload);
      if (event == null || event.orderId != orderId) return;
      final currentTracking = state.tracking;
      if (currentTracking == null) {
        unawaited(refreshTracking());
        return;
      }
      var foundTrip = false;
      TripStage? previousStage;
      for (final trip in currentTracking.trips) {
        if (trip.tripId == event.tripId) {
          foundTrip = true;
          previousStage = trip.stage;
          break;
        }
      }
      if (!foundTrip) {
        unawaited(refreshTracking());
        return;
      }
      final updated = currentTracking.applyLocationEvent(event);
      state = state.copyWith(tracking: updated);
      _syncTrackingTimer();
      final nextStage = TripStage.fromApi(event.stage);
      if (previousStage != null && previousStage != nextStage) {
        unawaited(refreshTracking());
      }
    });
  }

  void _syncTrackingTimer() {
    if (_shouldPollTracking) {
      _trackingTimer ??= Timer.periodic(
        _trackingPollInterval,
        (_) => unawaited(refreshTracking()),
      );
    } else {
      _stopTrackingTimer();
    }
  }

  void _stopTrackingTimer() {
    _trackingTimer?.cancel();
    _trackingTimer = null;
  }

  void _stopLiveTracking() {
    _tripLocationSub?.cancel();
    _tripLocationSub = null;
    _stopTrackingTimer();
  }

  Future<void> refreshTracking() async {
    if (state.detail?.deliveryMethod != DeliveryMethod.delivery ||
        _isTerminalOrder) {
      _stopLiveTracking();
      return;
    }
    try {
      final tracking = await _repository.getOrderTracking(orderId);
      if (_disposed || !mounted) return;
      state = state.copyWith(tracking: tracking);
      _syncTrackingTimer();
    } catch (_) {
      // Tracking may not have trips yet; keep order detail visible.
      if (!_disposed && mounted) {
        _syncTrackingTimer();
      }
    }
  }

  Future<void> cancelOrder(String reason) async {
    state = state.copyWith(isSubmittingCancel: true);
    try {
      final updated = await _repository.transitionOrder(
        orderId: orderId,
        request: OrderTransitionRequest(
          to: OrderStatus.cancelled,
          reason: reason,
        ),
      );
      if (_disposed || !mounted) return;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingCancel: false,
      );
      _stopLiveTracking();
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingCancel: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingCancel: false);
      }
      rethrow;
    }
  }

  Future<void> confirmReceipt() async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final updated = await _repository.confirmReceipt(orderId);
      if (_disposed || !mounted) return;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingAction: false,
      );
      _stopLiveTracking();
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<void> requestRework(String reason) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final updated = await _repository.transitionOrder(
        orderId: orderId,
        request: OrderTransitionRequest(
          to: OrderStatus.rework,
          reason: reason,
        ),
      );
      if (_disposed || !mounted) return;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingAction: false,
      );
      if (state.detail?.deliveryMethod == DeliveryMethod.delivery &&
          !_isTerminalOrder) {
        _ensureRealtimeBound();
        unawaited(refreshTracking());
      }
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<void> reportProblem(String reason) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final updated = await _repository.transitionOrder(
        orderId: orderId,
        request: OrderTransitionRequest(
          to: OrderStatus.disputed,
          reason: reason,
        ),
      );
      if (_disposed || !mounted) return;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingAction: false,
      );
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<void> createSupportTicket({
    required String subject,
    required String description,
  }) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      await _repository.createSupportTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );
      if (_disposed || !mounted) return;
      state = state.copyWith(isSubmittingAction: false);
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<void> answerExtension({required bool accept}) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final updated = await _repository.answerExtension(
        orderId: orderId,
        accept: accept,
      );
      if (_disposed || !mounted) return;
      state = state.copyWith(
        detail: state.detail?.withTimeline(updated),
        timeline: updated,
        isSubmittingAction: false,
      );
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<OrderTracking> rescheduleTrip({DateTime? startAtUtc}) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final tracking = await _repository.rescheduleTrip(
        orderId: orderId,
        startAtUtc: startAtUtc,
      );
      if (_disposed || !mounted) return tracking;
      state = state.copyWith(
        tracking: tracking,
        isSubmittingAction: false,
      );
      _syncTrackingTimer();
      return tracking;
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  Future<OrderClaimResult> fileClaim(OrderClaimRequest request) async {
    state = state.copyWith(isSubmittingAction: true);
    try {
      final result = await _repository.fileClaim(
        orderId: orderId,
        request: request,
      );
      if (_disposed || !mounted) return result;
      state = state.copyWith(isSubmittingAction: false);
      await load(silent: true);
      return result;
    } on ConflictFailure {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (!_disposed && mounted) {
        state = state.copyWith(isSubmittingAction: false);
      }
      rethrow;
    }
  }

  /// Starts a Paystack checkout session. Returns the `PaymentCheckout` on
  /// success, or `null` if an error was handled in state.
  Future<PaymentCheckout?> startPayment() async {
    if (state.isPaymentBusy) return null;
    state = state.copyWith(
      paymentPhase: PaymentUiPhase.starting,
      clearPaymentMessage: true,
    );
    try {
      final checkout = await _repository.startPayment(orderId);
      if (_disposed || !mounted) return null;
      state = state.copyWith(
        activePaymentReference: checkout.reference,
      );
      return checkout;
    } on ConflictFailure catch (failure) {
      if (_disposed || !mounted) return null;
      state = state.copyWith(
        paymentPhase: PaymentUiPhase.failed,
        paymentMessage: failure.message,
      );
      await load(silent: true);
      return null;
    } on AppFailure catch (failure) {
      if (_disposed || !mounted) return null;
      state = state.copyWith(
        paymentPhase: PaymentUiPhase.failed,
        paymentMessage: failure.message,
      );
      return null;
    } catch (_) {
      if (_disposed || !mounted) return null;
      state = state.copyWith(
        paymentPhase: PaymentUiPhase.failed,
        paymentMessage:
            CustomerOrdersRemoteDatasource.paymentsUnavailableMessage,
      );
      return null;
    }
  }

  /// Resets the payment UI phase if opening the checkout web view fails.
  void failPaymentLaunch(String message) {
    if (_disposed || !mounted) return;
    state = state.copyWith(
      paymentPhase: PaymentUiPhase.failed,
      paymentMessage: message,
    );
  }

  /// Polls `GET /api/payments/{reference}` every [_pollInterval] for up to
  /// [_pollMaxDuration] after the Paystack web view closes.
  Future<void> confirmPayment(String reference) async {
    state = state.copyWith(
      paymentPhase: PaymentUiPhase.confirming,
      activePaymentReference: reference,
      clearPaymentMessage: true,
    );

    final maxAttempts = _pollInterval.inMicroseconds <= 0
        ? 1
        : (_pollMaxDuration.inMicroseconds ~/ _pollInterval.inMicroseconds) + 1;

    for (var attempt = 0; attempt < maxAttempts; attempt++) {
      if (_disposed || !mounted) return;
      try {
        final payment = await _repository.getPayment(reference);
        if (_disposed || !mounted) return;

        if (payment.isSucceeded) {
          state = state.copyWith(
            paymentPhase: PaymentUiPhase.succeeded,
            paymentMessage: paymentSucceededMessage,
          );
          await load(silent: true);
          return;
        }
        if (payment.isFailed) {
          final reason = payment.failureReason?.trim();
          state = state.copyWith(
            paymentPhase: PaymentUiPhase.failed,
            paymentMessage: (reason != null && reason.isNotEmpty)
                ? reason
                : 'Payment did not succeed. Please try again.',
          );
          return;
        }
      } on AppFailure catch (failure) {
        if (_disposed || !mounted) return;
        if (attempt == maxAttempts - 1) {
          state = state.copyWith(
            paymentPhase: PaymentUiPhase.timedOut,
            paymentMessage: failure is NetworkFailure
                ? failure.message
                : paymentTimedOutMessage,
          );
          return;
        }
      } catch (_) {
        if (_disposed || !mounted) return;
        if (attempt == maxAttempts - 1) {
          state = state.copyWith(
            paymentPhase: PaymentUiPhase.timedOut,
            paymentMessage: paymentTimedOutMessage,
          );
          return;
        }
      }

      if (attempt < maxAttempts - 1) {
        await Future<void>.delayed(_pollInterval);
      }
    }

    if (_disposed || !mounted) return;
    state = state.copyWith(
      paymentPhase: PaymentUiPhase.timedOut,
      paymentMessage: paymentTimedOutMessage,
    );
  }

  Future<void> checkActivePaymentAgain() async {
    final reference = state.activePaymentReference;
    if (reference == null || reference.isEmpty) return;
    await confirmPayment(reference);
  }

  @override
  void dispose() {
    _disposed = true;
    _stopLiveTracking();
    super.dispose();
  }
}

final customerOrderDetailControllerProvider = StateNotifierProvider.autoDispose
    .family<CustomerOrderDetailController, CustomerOrderDetailState, String>(
  (ref, orderId) => CustomerOrderDetailController(
    orderId: orderId,
    repository: ref.watch(customerOrdersRepositoryProvider),
    realtime: ref.watch(realtimeNotificationServiceProvider),
    pollInterval: ref.watch(paymentPollIntervalProvider),
    pollMaxDuration: ref.watch(paymentPollMaxDurationProvider),
    trackingPollInterval: ref.watch(customerTrackingPollIntervalProvider),
    appConfig: ref.watch(appConfigProvider),
  ),
);
