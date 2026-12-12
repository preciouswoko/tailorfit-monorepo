import 'package:dio/dio.dart';

class PremiumRemoteDatasource {
  final Dio _dio;

  PremiumRemoteDatasource(this._dio);

  Future<Map<String, dynamic>> getMySubscription() async {
    final response = await _dio.get<Map<String, dynamic>>(
      '/api/subscriptions/me',
    );
    return response.data ?? const <String, dynamic>{};
  }

  Future<Map<String, dynamic>> startCheckout() async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/subscriptions/me/checkout',
    );
    return response.data ?? const <String, dynamic>{};
  }

  Future<Map<String, dynamic>> cancelRenewal() async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/subscriptions/me/cancel',
    );
    return response.data ?? const <String, dynamic>{};
  }

  Future<Map<String, dynamic>> getManageLink() async {
    final response = await _dio.get<Map<String, dynamic>>(
      '/api/subscriptions/me/manage-link',
    );
    return response.data ?? const <String, dynamic>{};
  }

  Future<Map<String, dynamic>> getMyScanQuota() async {
    final response = await _dio.get<Map<String, dynamic>>(
      '/api/scans/me/quota',
    );
    return response.data ?? const <String, dynamic>{};
  }
}
