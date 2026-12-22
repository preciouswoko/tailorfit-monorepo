/// Pure input validators matching `contracts/openapi.yaml` constraints.
abstract final class Validators {
  static final RegExp _emailRegex = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');
  static final RegExp _e164Regex = RegExp(r'^\+[1-9]\d{6,14}$');
  static final RegExp _sixDigitRegex = RegExp(r'^[0-9]{6}$');

  static String? email(String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) return 'Email is required.';
    if (!_emailRegex.hasMatch(trimmed)) return 'Enter a valid email address.';
    return null;
  }

  static String? emailOrPhone(String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) return 'Email or phone number is required.';
    if (trimmed.contains('@')) return email(trimmed);
    final cleaned = normalizeLoginPhone(trimmed);
    if (!_e164Regex.hasMatch(cleaned)) {
      return 'Enter a valid email or phone number (e.g. +2348012345678 or 08012345678).';
    }
    return null;
  }

  static String? optionalPhone(String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) return null;
    final cleaned = normalizePhone(trimmed);
    if (!_e164Regex.hasMatch(cleaned)) {
      return 'Use international format, e.g. +2348012345678.';
    }
    return null;
  }

  /// Combines a selected country dial code (e.g. `+234`) with a local or full
  /// phone number, stripping spaces/punctuation and leading national trunk
  /// zeros (so `+234` + `07068929971` becomes `+2347068929971`).
  static String combineCountryAndPhone(String dialCode, String input) {
    final cleaned = normalizePhone(input.trim());
    if (cleaned.isEmpty) return '';
    if (cleaned.startsWith('+')) return cleaned;
    final normalizedDial = dialCode.startsWith('+') ? dialCode : '+$dialCode';
    final dialDigits = normalizedDial.substring(1);
    if (cleaned.startsWith('00')) {
      return '+${cleaned.substring(2)}';
    }
    final withoutLeadingZeros = cleaned.replaceFirst(RegExp(r'^0+'), '');
    if (withoutLeadingZeros.isEmpty) return '';
    if (withoutLeadingZeros.startsWith(dialDigits) &&
        withoutLeadingZeros.length > dialDigits.length + 6) {
      return '+$withoutLeadingZeros';
    }
    return '$normalizedDial$withoutLeadingZeros';
  }

  static String? optionalLocalPhone(String dialCode, String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) return null;
    final combined = combineCountryAndPhone(dialCode, trimmed);
    if (!_e164Regex.hasMatch(combined)) {
      return 'Enter a valid phone number for $dialCode.';
    }
    return null;
  }

  static String? password(String? value) {
    final raw = value ?? '';
    if (raw.isEmpty) return 'Password is required.';
    if (raw.length < 8) return 'Password must be at least 8 characters.';
    return null;
  }

  static String? requiredPassword(String? value) {
    if ((value ?? '').isEmpty) return 'Password is required.';
    return null;
  }

  static String? fullName(String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) return 'Full name is required.';
    if (trimmed.length > 120) return 'Name must be 120 characters or fewer.';
    return null;
  }

  static String? verificationCode(String? value) {
    final trimmed = value?.trim() ?? '';
    if (!_sixDigitRegex.hasMatch(trimmed)) {
      return 'Enter the 6-digit code sent to your email.';
    }
    return null;
  }

  static String normalizePhone(String input) {
    return input.replaceAll(RegExp(r'[\s\-\.\(\)]'), '');
  }

  /// Normalizes phone input for sign-in, auto-converting local 11-digit
  /// Nigerian numbers (e.g. `08012345678`) to `+2348012345678`.
  static String normalizeLoginPhone(String input) {
    final cleaned = normalizePhone(input.trim());
    if (RegExp(r'^0[789]\d{9}$').hasMatch(cleaned)) {
      return '+234${cleaned.substring(1)}';
    }
    return cleaned;
  }

  static bool looksLikeEmail(String input) => input.trim().contains('@');
}
