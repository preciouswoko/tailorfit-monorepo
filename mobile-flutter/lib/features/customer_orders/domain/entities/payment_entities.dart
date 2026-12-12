/// Hosted checkout session returned by `POST /api/orders/{orderId}/payments`.
class PaymentCheckout {
  final String paymentId;
  final String reference;
  final String provider;
  final String authorizationUrl;
  final String? accessCode;
  final int amountMinor;
  final String currency;
  final int taxMinor;

  const PaymentCheckout({
    required this.paymentId,
    required this.reference,
    required this.provider,
    required this.authorizationUrl,
    this.accessCode,
    required this.amountMinor,
    required this.currency,
    this.taxMinor = 0,
  });
}

enum PaymentStatus {
  pending('Pending'),
  succeeded('Succeeded'),
  failed('Failed');

  final String apiValue;
  const PaymentStatus(this.apiValue);

  static PaymentStatus fromApi(String? raw) {
    for (final value in values) {
      if (value.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) {
        return value;
      }
    }
    return PaymentStatus.pending;
  }
}

/// Payment status returned by `GET /api/payments/{reference}`.
class PaymentResult {
  final String paymentId;
  final String orderId;
  final String reference;
  final String provider;
  final PaymentStatus status;
  final int amountMinor;
  final String currency;
  final int taxMinor;
  final String? failureReason;
  final DateTime createdAtUtc;
  final DateTime? paidAtUtc;

  const PaymentResult({
    required this.paymentId,
    required this.orderId,
    required this.reference,
    required this.provider,
    required this.status,
    required this.amountMinor,
    required this.currency,
    this.taxMinor = 0,
    this.failureReason,
    required this.createdAtUtc,
    this.paidAtUtc,
  });

  bool get isSucceeded => status == PaymentStatus.succeeded;
  bool get isFailed => status == PaymentStatus.failed;
  bool get isPending => status == PaymentStatus.pending;
}
