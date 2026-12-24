/// Bank entry from `GET /api/payouts/banks`.
class PayoutBank {
  final String code;
  final String name;

  const PayoutBank({
    required this.code,
    required this.name,
  });
}

/// Confirmed payout bank account from `GET/PUT /api/payouts/account`.
class PayoutAccount {
  final String bankCode;
  final String bankName;
  final String accountNumberMasked;
  final String accountName;
  final String currency;
  final DateTime verifiedAtUtc;
  final DateTime payableFromUtc;

  const PayoutAccount({
    required this.bankCode,
    required this.bankName,
    required this.accountNumberMasked,
    required this.accountName,
    required this.currency,
    required this.verifiedAtUtc,
    required this.payableFromUtc,
  });
}

enum PayoutStatus {
  queued('Queued', 'Queued'),
  held('Held', 'On hold'),
  sending('Sending', 'Sending'),
  sent('Sent', 'Sent'),
  paid('Paid', 'Paid'),
  failed('Failed', 'Failed');

  final String apiValue;
  final String label;
  const PayoutStatus(this.apiValue, this.label);

  static PayoutStatus fromApi(String? raw) {
    for (final s in values) {
      if (s.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return s;
    }
    return PayoutStatus.queued;
  }
}

enum PayoutPurpose {
  tailorAdvance('TailorAdvance', 'Advance when the fabric arrived'),
  tailorBalance('TailorBalance', 'Balance on completion'),
  tripPay('TripPay', 'Trip pay'),
  tripChargeReturn('TripChargeReturn', 'Remake trip given back');

  final String apiValue;
  final String plainLabel;
  const PayoutPurpose(this.apiValue, this.plainLabel);

  static PayoutPurpose fromApi(String? raw) {
    for (final p in values) {
      if (p.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return p;
    }
    return PayoutPurpose.tailorBalance;
  }
}

class PayoutItem {
  final String payoutId;
  final String userId;
  final String kind;
  final PayoutPurpose purpose;
  final String orderId;
  final String? tripId;
  final int amountMinor;
  final String currency;
  final PayoutStatus status;
  final String? blockedReason;
  final String? holdReason;
  final String? failureReason;
  final int attempts;
  final DateTime createdAtUtc;
  final DateTime? sentAtUtc;
  final DateTime? paidAtUtc;

  const PayoutItem({
    required this.payoutId,
    required this.userId,
    required this.kind,
    required this.purpose,
    required this.orderId,
    this.tripId,
    required this.amountMinor,
    required this.currency,
    required this.status,
    this.blockedReason,
    this.holdReason,
    this.failureReason,
    required this.attempts,
    required this.createdAtUtc,
    this.sentAtUtc,
    this.paidAtUtc,
  });
}

class PayoutPage {
  final List<PayoutItem> items;
  final int page;
  final int pageSize;
  final int total;

  const PayoutPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

enum FabricInvoiceStatus {
  unpaid('Unpaid', 'Unpaid'),
  paid('Paid', 'Paid'),
  waived('Waived', 'Waived');

  final String apiValue;
  final String label;
  const FabricInvoiceStatus(this.apiValue, this.label);

  static FabricInvoiceStatus fromApi(String? raw) {
    for (final s in values) {
      if (s.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return s;
    }
    return FabricInvoiceStatus.unpaid;
  }
}

class FabricInvoice {
  final String invoiceId;
  final String orderId;
  final String userId;
  final String liableParty;
  final String? tripId;
  final int amountMinor;
  final int paidMinor;
  final int outstandingMinor;
  final String currency;
  final FabricInvoiceStatus status;
  final String reason;
  final String agreementVersion;
  final DateTime agreementAcceptedAtUtc;
  final DateTime issuedAtUtc;
  final DateTime dueAtUtc;
  final String? paymentReference;
  final DateTime? settledAtUtc;
  final String? waiveReason;

  const FabricInvoice({
    required this.invoiceId,
    required this.orderId,
    required this.userId,
    required this.liableParty,
    this.tripId,
    required this.amountMinor,
    required this.paidMinor,
    required this.outstandingMinor,
    required this.currency,
    required this.status,
    required this.reason,
    required this.agreementVersion,
    required this.agreementAcceptedAtUtc,
    required this.issuedAtUtc,
    required this.dueAtUtc,
    this.paymentReference,
    this.settledAtUtc,
    this.waiveReason,
  });
}

class FabricInvoicePage {
  final List<FabricInvoice> items;
  final int page;
  final int pageSize;
  final int total;

  const FabricInvoicePage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  bool get hasMore => page * pageSize < total;
}

/// Kind of entry in a tailor's debt ledger (`TailorDebt` in `contracts/openapi.yaml`).
enum TailorDebtKind {
  tailorCharged('TailorCharged', 'Charged'),
  tripChargeReturned('TripChargeReturned', 'Remake trip given back'),
  debtRecovered('DebtRecovered', 'Recovered from payout'),
  debtPaid('DebtPaid', 'Paid by bank transfer'),
  debtWaived('DebtWaived', 'Waived'),
  unknown('Unknown', 'Adjustment');

  final String apiValue;
  final String label;
  const TailorDebtKind(this.apiValue, this.label);

  static TailorDebtKind fromApi(String? raw) {
    final normalized = (raw ?? '').trim().toLowerCase();
    for (final value in values) {
      if (value != TailorDebtKind.unknown &&
          value.apiValue.toLowerCase() == normalized) {
        return value;
      }
    }
    return TailorDebtKind.unknown;
  }
}

class TailorDebtEntry {
  final TailorDebtKind kind;
  final String? orderId;
  final int amountMinor;
  final String description;
  final DateTime atUtc;

  const TailorDebtEntry({
    required this.kind,
    this.orderId,
    required this.amountMinor,
    required this.description,
    required this.atUtc,
  });
}

/// Tailor's current balance owed to TailorFit (`GET /api/payouts/me/owed`).
class TailorDebt {
  final String tailorUserId;
  final int owedMinor;
  final String currency;
  final List<TailorDebtEntry> entries;

  const TailorDebt({
    required this.tailorUserId,
    required this.owedMinor,
    required this.currency,
    required this.entries,
  });
}
