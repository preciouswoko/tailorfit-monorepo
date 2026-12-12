import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/config/app_config.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../data/datasources/customer_orders_remote_datasource.dart';
import '../../data/repositories/customer_orders_repository_impl.dart';
import '../../domain/entities/payment_entities.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import '../widgets/paystack_webview_page.dart';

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
  final bool isLoading;
  final bool isSubmittingCancel;
  final Object? error;

  final PaymentUiPhase paymentPhase;
  final String? activePaymentReference;
  final String? paymentMessage;

  const CustomerOrderDetailState({
    this.detail,
    this.timeline,
    this.isLoading = true,
    this.isSubmittingCancel = false,
    this.error,
    this.paymentPhase = PaymentUiPhase.idle,
    this.activePaymentReference,
    this.paymentMessage,
  });

  bool get isPaymentBusy =>
      paymentPhase == PaymentUiPhase.starting ||
      paymentPhase == PaymentUiPhase.confirming;

  CustomerOrderDetailState copyWith({
    CustomerOrderDetail? detail,
    OrderTimeline? timeline,
    bool? isLoading,
    bool? isSubmittingCancel,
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
      isLoading: isLoading ?? this.isLoading,
      isSubmittingCancel: isSubmittingCancel ?? this.isSubmittingCancel,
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

  final String orderId;
  final CustomerOrdersRepository _repository;
  final Duration _pollInterval;
  final Duration _pollMaxDuration;
  final AppConfig _appConfig;

  bool _disposed = false;

  CustomerOrderDetailController({
    required this.orderId,
    required CustomerOrdersRepository repository,
    required Duration pollInterval,
    required Duration pollMaxDuration,
    required AppConfig appConfig,
  })  : _repository = repository,
        _pollInterval = pollInterval,
        _pollMaxDuration = pollMaxDuration,
        _appConfig = appConfig,
        super(const CustomerOrderDetailState()) {
    unawaited(load());
  }

  String get paymentCallbackUrl => _appConfig.paymentCallbackUrl;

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
    } catch (error) {
      if (_disposed || !mounted) return;
      state = state.copyWith(isLoading: false, error: error);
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
    super.dispose();
  }
}

final customerOrderDetailControllerProvider = StateNotifierProvider.autoDispose
    .family<CustomerOrderDetailController, CustomerOrderDetailState, String>(
  (ref, orderId) => CustomerOrderDetailController(
    orderId: orderId,
    repository: ref.watch(customerOrdersRepositoryProvider),
    pollInterval: ref.watch(paymentPollIntervalProvider),
    pollMaxDuration: ref.watch(paymentPollMaxDurationProvider),
    appConfig: ref.watch(appConfigProvider),
  ),
);
