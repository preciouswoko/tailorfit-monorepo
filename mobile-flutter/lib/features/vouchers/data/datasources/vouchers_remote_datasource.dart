import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/voucher_entities.dart';
import '../models/voucher_models.dart';

class VouchersRemoteDatasource {
  static const int pageSize = 20;

  final Dio _dio;

  VouchersRemoteDatasource(this._dio);

  Future<List<CustomerVoucher>> getMyVouchers({String? tailorId}) async {
    try {
      final response = await _dio.get<List<dynamic>>(
        ApiPaths.pricingMeVouchers,
        queryParameters: tailorId == null || tailorId.isEmpty
            ? null
            : <String, dynamic>{'tailorId': tailorId},
      );
      return (response.data ?? const <dynamic>[])
          .whereType<Map>()
          .map(
            (e) => VoucherModels.parseCustomerVoucher(
              Map<String, dynamic>.from(e),
            ),
          )
          .toList();
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<CustomerVoucher> saveCode(String code) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.pricingMeVouchers,
        data: {'code': VoucherRules.normalizeCode(code)},
      );
      return VoucherModels.parseCustomerVoucher(response.data ?? const {});
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<TailorVoucherPage> getTailorVouchers({int page = 1}) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.pricingMeTailorVouchers,
        queryParameters: <String, dynamic>{'page': page, 'pageSize': pageSize},
      );
      return VoucherModels.parseTailorVoucherPage(response.data ?? const {});
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<TailorVoucher> createTailorVoucher(
    CreateTailorVoucherInput input,
  ) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.pricingMeTailorVouchers,
        data: VoucherModels.createTailorVoucherToJson(input),
      );
      return VoucherModels.parseTailorVoucher(response.data ?? const {});
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<TailorVoucher> stopTailorVoucher(String voucherId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.pricingMeTailorVoucherStop(voucherId),
      );
      return VoucherModels.parseTailorVoucher(response.data ?? const {});
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }
}
