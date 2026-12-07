/// Formats minor-unit currency values returned by the TailorFit API.
abstract final class CurrencyFormatter {
  /// Formats NGN minor units (kobo) as naira, e.g. `4500000` -> `₦45,000`
  /// and `4500050` -> `₦45,000.50`.
  static String formatNaira(int minorUnits) {
    final isNegative = minorUnits < 0;
    final absMinor = minorUnits.abs();
    final naira = absMinor ~/ 100;
    final kobo = absMinor % 100;

    final grouped = _groupThousands(naira.toString());
    final prefix = isNegative ? '-₦' : '₦';
    if (kobo == 0) {
      return '$prefix$grouped';
    }
    return '$prefix$grouped.${kobo.toString().padLeft(2, '0')}';
  }

  static String _groupThousands(String digits) {
    final buffer = StringBuffer();
    final len = digits.length;
    for (var i = 0; i < len; i++) {
      if (i > 0 && (len - i) % 3 == 0) {
        buffer.write(',');
      }
      buffer.write(digits[i]);
    }
    return buffer.toString();
  }
}
