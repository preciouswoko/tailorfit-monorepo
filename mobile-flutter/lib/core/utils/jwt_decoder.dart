import 'dart:convert';

/// Decodes unverified JWT claims on the client for routing and display only.
/// Authorization is always enforced server-side.
abstract final class JwtDecoder {
  static const String _msRoleClaim =
      'http://schemas.microsoft.com/ws/2008/06/identity/claims/role';
  static const String _msNameIdClaim =
      'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier';
  static const String _msEmailClaim =
      'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress';

  static Map<String, dynamic> decodePayload(String jwt) {
    final parts = jwt.split('.');
    if (parts.length != 3) {
      throw const FormatException('Invalid JWT structure.');
    }
    final normalized = base64Url.normalize(parts[1]);
    final decoded = utf8.decode(base64Url.decode(normalized));
    final map = jsonDecode(decoded);
    if (map is! Map<String, dynamic>) {
      throw const FormatException('Invalid JWT payload.');
    }
    return map;
  }

  static String? extractRole(String jwt) {
    final payload = decodePayload(jwt);
    final raw = payload[_msRoleClaim] ?? payload['role'];
    return raw is String && raw.isNotEmpty ? raw : null;
  }

  static String? extractUserId(String jwt) {
    final payload = decodePayload(jwt);
    final raw = payload[_msNameIdClaim] ?? payload['sub'];
    return raw is String && raw.isNotEmpty ? raw : null;
  }

  static String? extractEmail(String jwt) {
    final payload = decodePayload(jwt);
    final raw = payload[_msEmailClaim] ?? payload['email'];
    return raw is String && raw.isNotEmpty ? raw : null;
  }

  static DateTime? extractExpiryUtc(String jwt) {
    final payload = decodePayload(jwt);
    final exp = payload['exp'];
    if (exp is int) {
      return DateTime.fromMillisecondsSinceEpoch(exp * 1000, isUtc: true);
    }
    return null;
  }
}
