import '../../domain/entities/earnings_entities.dart';

abstract final class EarningsModels {
  static DateTime _parseDate(Object? raw) {
    if (raw is String && raw.isNotEmpty) {
      return DateTime.tryParse(raw)?.toUtc() ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
    }
    return DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
  }

  static DateTime? _parseNullableDate(Object? raw) {
    if (raw is String && raw.isNotEmpty) {
      return DateTime.tryParse(raw)?.toUtc();
    }
    return null;
  }

  static int _toInt(Object? raw, {int fallback = 0}) {
    if (raw is int) return raw;
    if (raw is num) return raw.toInt();
    if (raw is String) return int.tryParse(raw) ?? fallback;
    return fallback;
  }

  static PayoutBank parseBank(Map<String, dynamic> json) {
    return PayoutBank(
      code: (json['code'] ?? '').toString(),
      name: (json['name'] ?? '').toString(),
    );
  }

  static PayoutAccount parsePayoutAccount(Map<String, dynamic> json) {
    return PayoutAccount(
      bankCode: (json['bankCode'] ?? '').toString(),
      bankName: (json['bankName'] ?? '').toString(),
      accountNumberMasked: (json['accountNumberMasked'] ?? '').toString(),
      accountName: (json['accountName'] ?? '').toString(),
      currency: (json['currency'] ?? 'NGN').toString(),
      verifiedAtUtc: _parseDate(json['verifiedAtUtc']),
      payableFromUtc: _parseDate(json['payableFromUtc']),
    );
  }

  static PayoutItem parsePayout(Map<String, dynamic> json) {
    return PayoutItem(
      payoutId: (json['payoutId'] ?? '').toString(),
      userId: (json['userId'] ?? '').toString(),
      kind: (json['kind'] ?? 'Tailor').toString(),
      purpose: PayoutPurpose.fromApi(json['purpose']?.toString()),
      orderId: (json['orderId'] ?? '').toString(),
      tripId: json['tripId'] as String?,
      amountMinor: _toInt(json['amountMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      status: PayoutStatus.fromApi(json['status']?.toString()),
      blockedReason: json['blockedReason'] as String?,
      holdReason: json['holdReason'] as String?,
      failureReason: json['failureReason'] as String?,
      attempts: _toInt(json['attempts']),
      createdAtUtc: _parseDate(json['createdAtUtc']),
      sentAtUtc: _parseNullableDate(json['sentAtUtc']),
      paidAtUtc: _parseNullableDate(json['paidAtUtc']),
    );
  }

  static PayoutPage parsePayoutPage(Map<String, dynamic> json) {
    final rawItems = json['items'] as List<dynamic>? ?? const [];
    return PayoutPage(
      items:
          rawItems.whereType<Map<String, dynamic>>().map(parsePayout).toList(),
      page: _toInt(json['page'], fallback: 1),
      pageSize: _toInt(json['pageSize'], fallback: 20),
      total: _toInt(json['total']),
    );
  }

  static FabricInvoice parseFabricInvoice(Map<String, dynamic> json) {
    return FabricInvoice(
      invoiceId: (json['invoiceId'] ?? '').toString(),
      orderId: (json['orderId'] ?? '').toString(),
      userId: (json['userId'] ?? '').toString(),
      liableParty: (json['liableParty'] ?? 'Tailor').toString(),
      tripId: json['tripId'] as String?,
      amountMinor: _toInt(json['amountMinor']),
      paidMinor: _toInt(json['paidMinor']),
      outstandingMinor: _toInt(json['outstandingMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      status: FabricInvoiceStatus.fromApi(json['status']?.toString()),
      reason: (json['reason'] ?? '').toString(),
      agreementVersion: (json['agreementVersion'] ?? '').toString(),
      agreementAcceptedAtUtc: _parseDate(json['agreementAcceptedAtUtc']),
      issuedAtUtc: _parseDate(json['issuedAtUtc']),
      dueAtUtc: _parseDate(json['dueAtUtc']),
      paymentReference: json['paymentReference'] as String?,
      settledAtUtc: _parseNullableDate(json['settledAtUtc']),
      waiveReason: json['waiveReason'] as String?,
    );
  }

  static FabricInvoicePage parseFabricInvoicePage(Map<String, dynamic> json) {
    final rawItems = json['items'] as List<dynamic>? ?? const [];
    return FabricInvoicePage(
      items: rawItems
          .whereType<Map<String, dynamic>>()
          .map(parseFabricInvoice)
          .toList(),
      page: _toInt(json['page'], fallback: 1),
      pageSize: _toInt(json['pageSize'], fallback: 20),
      total: _toInt(json['total']),
    );
  }

  static TailorDebtEntry parseTailorDebtEntry(Map<String, dynamic> json) {
    return TailorDebtEntry(
      kind: TailorDebtKind.fromApi(json['kind']?.toString()),
      orderId: json['orderId'] as String?,
      amountMinor: _toInt(json['amountMinor']),
      description: (json['description'] ?? '').toString(),
      atUtc: _parseDate(json['atUtc']),
    );
  }

  static TailorDebt parseTailorDebt(Map<String, dynamic> json) {
    final rawEntries = json['entries'] as List<dynamic>? ?? const [];
    return TailorDebt(
      tailorUserId: (json['tailorUserId'] ?? '').toString(),
      owedMinor: _toInt(json['owedMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      entries: rawEntries
          .whereType<Map<String, dynamic>>()
          .map(parseTailorDebtEntry)
          .toList(),
    );
  }
}
