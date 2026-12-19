import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/earnings_entities.dart';
import '../models/earnings_models.dart';

class EarningsRemoteDatasource {
  static const String bankCheckUnavailableMessage =
      "Bank details can't be checked right now, try again later.";

  final Dio _dio;

  EarningsRemoteDatasource(this._dio);

  Future<PayoutAccount?> getPayoutAccount() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.payoutAccount);
      return EarningsModels.parsePayoutAccount(response.data ?? const {});
    } on DioException catch (e) {
      if (e.response?.statusCode == 404) return null;
      throw DioErrorMapper.map(e);
    }
  }

  Future<List<PayoutBank>> listBanks() async {
    try {
      final response = await _dio.get<List<dynamic>>(ApiPaths.payoutBanks);
      final raw = response.data ?? const [];
      return raw
          .whereType<Map<String, dynamic>>()
          .map(EarningsModels.parseBank)
          .toList();
    } on DioException catch (e) {
      final code = e.response?.statusCode;
      if (code == 502 || code == 503) {
        throw const ServerFailure(bankCheckUnavailableMessage);
      }
      throw DioErrorMapper.map(e);
    }
  }

  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  }) async {
    try {
      final headers = <String, dynamic>{};
      if (locationHeader != null && locationHeader.trim().isNotEmpty) {
        headers['X-TailorFit-Location'] = locationHeader.trim();
      }
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.payoutAccount,
        data: {
          'bankCode': bankCode,
          'accountNumber': accountNumber,
        },
        options: headers.isEmpty ? null : Options(headers: headers),
      );
      return EarningsModels.parsePayoutAccount(response.data ?? const {});
    } on DioException catch (e) {
      final code = e.response?.statusCode;
      if (code == 502 || code == 503) {
        throw const ServerFailure(bankCheckUnavailableMessage);
      }
      if (code == 403) {
        final serverMsg = _extractServerMessage(e.response?.data) ??
            "This bank account can't be used.";
        throw ForbiddenFailure(serverMsg);
      }
      if (code == 400) {
        final serverMsg = _extractServerMessage(e.response?.data) ??
            "The bank couldn't find that account. Check the bank and 10-digit account number.";
        throw ValidationFailure(serverMsg);
      }
      throw DioErrorMapper.map(e);
    }
  }

  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.payoutsMe,
        queryParameters: {
          if (status != null) 'status': status.apiValue,
          'page': page < 1 ? 1 : page,
          'pageSize': pageSize.clamp(1, 50),
        },
      );
      return EarningsModels.parsePayoutPage(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.payoutFabricInvoices,
        queryParameters: {
          if (status != null) 'status': status.apiValue,
          'page': page < 1 ? 1 : page,
          'pageSize': pageSize.clamp(1, 50),
        },
      );
      return EarningsModels.parseFabricInvoicePage(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.supportTickets,
        data: {
          'orderId': orderId,
          'subject': subject,
          'description': description,
        },
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<TailorDebt> getTailorDebt() async {
    try {
      final response =
          await _dio.get<Map<String, dynamic>>(ApiPaths.payoutsMeOwed);
      return EarningsModels.parseTailorDebt(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  static String? _extractServerMessage(Object? data) {
    if (data is Map) {
      for (final key in ['error', 'detail', 'message', 'title']) {
        final v = data[key];
        if (v is String && v.trim().isNotEmpty) return v.trim();
      }
    }
    return null;
  }
}
