import '../../../../core/utils/currency_formatter.dart';

enum VoucherKind {
  percent('Percent'),
  amount('Amount');

  final String apiValue;
  const VoucherKind(this.apiValue);

  static VoucherKind fromApi(String? raw) =>
      raw?.toLowerCase() == 'amount' ? amount : percent;
}

/// What a voucher takes off and when it works. Money is in kobo.
class VoucherTerms {
  final String voucherId;
  final String code;
  final String description;
  final VoucherKind kind;
  final int? percentBps;
  final int? amountMinor;
  final int? maxDiscountMinor;

  /// The lowest garment price it works on; 0 for any.
  final int minOrderMinor;
  final DateTime? expiresAtUtc;

  const VoucherTerms({
    required this.voucherId,
    required this.code,
    required this.description,
    required this.kind,
    this.percentBps,
    this.amountMinor,
    this.maxDiscountMinor,
    this.minOrderMinor = 0,
    this.expiresAtUtc,
  });

  /// "10% off, up to ₦5,000" or "₦5,000 off".
  String get valueLabel {
    if (kind == VoucherKind.amount) {
      return '${CurrencyFormatter.formatNaira(amountMinor ?? 0)} off';
    }
    final percent = (percentBps ?? 0) / 100;
    final text = percent == percent.roundToDouble()
        ? percent.toStringAsFixed(0)
        : percent.toString();
    final most = maxDiscountMinor;
    return most == null
        ? '$text% off'
        : '$text% off, up to ${CurrencyFormatter.formatNaira(most)}';
  }

  bool worksOnPrice(int garmentPriceMinor) =>
      garmentPriceMinor >= minOrderMinor;
}

/// A voucher the signed-in customer can use now.
class CustomerVoucher {
  final VoucherTerms terms;
  final int usesLeft;

  /// Set when it only works on orders with this tailor.
  final String? tailorId;
  final String? tailorName;

  const CustomerVoucher({
    required this.terms,
    required this.usesLeft,
    this.tailorId,
    this.tailorName,
  });

  String get giverLabel {
    if (tailorId == null) return 'From TailorFit';
    final name = tailorName?.trim() ?? '';
    return name.isEmpty ? 'From your tailor' : 'Only with $name';
  }
}

enum TailorVoucherState {
  active('Active', 'Active'),
  ended('Ended', 'Ended'),
  stopped('Stopped', 'Stopped');

  final String apiValue;
  final String label;
  const TailorVoucherState(this.apiValue, this.label);

  static TailorVoucherState fromApi(String? raw) => values.firstWhere(
        (state) => state.apiValue.toLowerCase() == raw?.toLowerCase(),
        orElse: () => ended,
      );
}

/// One of the signed-in tailor's own discount codes.
class TailorVoucher {
  final VoucherTerms terms;
  final int? maxUses;
  final int maxUsesPerCustomer;

  /// Shown to every customer checking out with this tailor.
  final bool listed;
  final int uses;
  final int discountGivenMinor;
  final TailorVoucherState state;

  const TailorVoucher({
    required this.terms,
    this.maxUses,
    required this.maxUsesPerCustomer,
    required this.listed,
    required this.uses,
    required this.discountGivenMinor,
    required this.state,
  });
}

class TailorVoucherPage {
  final List<TailorVoucher> items;
  final int page;
  final int total;

  const TailorVoucherPage({
    required this.items,
    required this.page,
    required this.total,
  });
}

/// The API's limits on a code, checked before sending.
abstract final class VoucherRules {
  static const int codeMaxLength = 20;
  static const int descriptionMaxLength = 120;
  static const int usesPerCustomerMax = 100;
  static final RegExp _code = RegExp(r'^[A-Z0-9-]{4,20}$');

  static String normalizeCode(String raw) => raw.trim().toUpperCase();

  static String? codeProblem(String raw) => _code.hasMatch(normalizeCode(raw))
      ? null
      : 'Use 4 to 20 letters, numbers or hyphens.';

  /// Naira as typed ("5,000" or "5000.50") to kobo, or null unless above zero.
  static int? parseNaira(String raw) =>
      _parseHundredths(raw.replaceAll(RegExp(r'[₦,\s]'), ''));

  /// A percentage as typed to basis points, or null unless above 0 and up to 100.
  static int? parsePercent(String raw) {
    final bps = _parseHundredths(raw.replaceAll(RegExp(r'[%\s]'), ''));
    return bps == null || bps > 10000 ? null : bps;
  }

  /// A whole number of at least 1, or null.
  static int? parseCount(String raw) {
    final value = int.tryParse(raw.trim());
    return value == null || value < 1 ? null : value;
  }

  static int? _parseHundredths(String text) {
    if (!RegExp(r'^\d{1,10}(\.\d{1,2})?$').hasMatch(text)) return null;
    final value = (double.parse(text) * 100).round();
    return value > 0 ? value : null;
  }
}

class CreateTailorVoucherInput {
  final String code;
  final String description;
  final VoucherKind kind;
  final int? percentBps;
  final int? amountMinor;
  final int? maxDiscountMinor;
  final int? minOrderMinor;
  final DateTime? expiresAt;
  final int? maxUses;
  final int maxUsesPerCustomer;
  final bool listed;

  const CreateTailorVoucherInput({
    required this.code,
    required this.description,
    required this.kind,
    this.percentBps,
    this.amountMinor,
    this.maxDiscountMinor,
    this.minOrderMinor,
    this.expiresAt,
    this.maxUses,
    this.maxUsesPerCustomer = 1,
    required this.listed,
  });
}
