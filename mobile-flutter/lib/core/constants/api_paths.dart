/// API endpoint paths from `contracts/openapi.yaml`.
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

  static const String realtimeHub = '/hubs/tailorfit';
}
