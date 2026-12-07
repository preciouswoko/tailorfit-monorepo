/// API endpoint paths matching `contracts/openapi.yaml`.
abstract final class ApiPaths {
  static const String authRegister = '/api/auth/register';
  static const String authLogin = '/api/auth/login';
  static const String authLoginVerify = '/api/auth/login/verify';
  static const String authRefresh = '/api/auth/refresh';
  static const String authLogout = '/api/auth/logout';
  static const String authPasswordResetRequest =
      '/api/auth/password-reset/request';
  static const String authPasswordResetConfirm =
      '/api/auth/password-reset/confirm';
  static const String authDeviceToken = '/api/auth/device-token';

  static const String legalDocumentsCurrent = '/api/legal/documents/current';
  static const String legalMe = '/api/legal/me';
  static const String legalMeAccept = '/api/legal/me/accept';

  static const String complianceMe = '/api/compliance/me';
  static const String complianceNextOfKin = '/api/compliance/me/next-of-kin';
  static const String complianceGuarantors = '/api/compliance/me/guarantors';
  static String complianceGuarantor(String guarantorId) =>
      '/api/compliance/me/guarantors/$guarantorId';

  static const String securityDevices = '/api/security/me/devices';
  static String securityDevice(String deviceId) =>
      '/api/security/me/devices/$deviceId';
  static const String securityEvents = '/api/security/me/events';
  static const String securitySignOutEverywhere =
      '/api/security/me/sign-out-everywhere';

  static const String designs = '/api/designs';
  static const String designsBestSellers = '/api/designs/best-sellers';
  static String design(String designId) => '/api/designs/$designId';

  static const String tailors = '/api/tailors';
  static String tailor(String tailorId) => '/api/tailors/$tailorId';
  static String tailorDesigns(String tailorId) =>
      '/api/tailors/$tailorId/designs';

  static const String realtimeHub = '/hubs/tailorfit';
}
