import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../checkout/data/models/checkout_models.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/data/models/tailor_order_models.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/payment_entities.dart';
import '../models/payment_models.dart';

class CustomerOrdersRemoteDatasource {
  static const String paymentsUnavailableMessage =
      'Payments are unavailable right now, try again later.';

  final Dio _dio;

  CustomerOrdersRemoteDatasource(this._dio);

  Future<CustomerOrderDetail> getOrderDetail(String orderId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.order(orderId),
      );
      return CheckoutModels.parseCustomerOrderDetail(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<OrderTimeline> getOrderTimeline(String orderId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.orderTimeline(orderId),
      );
      return TailorOrderModels.parseTimeline(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderTransitions(orderId),
        data: request.toJson(),
      );
      return TailorOrderModels.parseTimeline(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<PaymentCheckout> startPayment(String orderId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderPayments(orderId),
      );
      return PaymentModels.parsePaymentCheckout(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      final status = error.response?.statusCode;
      if (status == 502 || status == 503) {
        throw ServerFailure(paymentsUnavailableMessage, status);
      }
      throw DioErrorMapper.map(error);
    }
  }

  Future<PaymentResult> getPayment(String reference) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.payment(reference),
      );
      return PaymentModels.parsePaymentResult(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }
}
