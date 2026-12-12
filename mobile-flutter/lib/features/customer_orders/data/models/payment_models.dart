import '../../domain/entities/payment_entities.dart';

abstract final class PaymentModels {
  static PaymentCheckout parsePaymentCheckout(Map<String, dynamic> json) {
    return PaymentCheckout(
      paymentId: json['paymentId']?.toString() ?? '',
      reference: json['reference']?.toString() ?? '',
      provider: json['provider']?.toString() ?? 'paystack',
      authorizationUrl: json['authorizationUrl']?.toString() ?? '',
      accessCode: json['accessCode']?.toString(),
      amountMinor: (json['amountMinor'] as num?)?.toInt() ?? 0,
      currency: json['currency']?.toString() ?? 'NGN',
      taxMinor: (json['taxMinor'] as num?)?.toInt() ?? 0,
    );
  }

  static PaymentResult parsePaymentResult(Map<String, dynamic> json) {
    return PaymentResult(
      paymentId: json['paymentId']?.toString() ?? '',
      orderId: json['orderId']?.toString() ?? '',
      reference: json['reference']?.toString() ?? '',
      provider: json['provider']?.toString() ?? 'paystack',
      status: PaymentStatus.fromApi(json['status']?.toString()),
      amountMinor: (json['amountMinor'] as num?)?.toInt() ?? 0,
      currency: json['currency']?.toString() ?? 'NGN',
      taxMinor: (json['taxMinor'] as num?)?.toInt() ?? 0,
      failureReason: json['failureReason']?.toString(),
      createdAtUtc:
          _parseDateTime(json['createdAtUtc']) ?? DateTime.now().toUtc(),
      paidAtUtc: _parseDateTime(json['paidAtUtc']),
    );
  }

  static DateTime? _parseDateTime(Object? raw) {
    if (raw == null) return null;
    final text = raw.toString().trim();
    if (text.isEmpty) return null;
    return DateTime.tryParse(text);
  }
}
