import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../../checkout/data/models/checkout_models.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/data/models/tailor_order_models.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/handover_pin_setting.dart';
import '../../domain/entities/payment_entities.dart';
import '../models/payment_models.dart';

class CustomerOrdersRemoteDatasource {
  static const String paymentsUnavailableMessage =
      'Payments are unavailable right now, try again later.';

  final Dio _dio;

  CustomerOrdersRemoteDatasource(this._dio);

  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.ordersMe,
        queryParameters: <String, dynamic>{
          if (group != null) 'group': group.apiValue,
          'page': page,
          'pageSize': pageSize,
        },
      );
      return TailorOrderModels.parsePage(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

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

  Future<OrderTracking> getOrderTracking(String orderId) async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.orderTracking(orderId),
      );
      return TailorOrderModels.parseOrderTracking(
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

  Future<OrderTimeline> confirmReceipt(String orderId) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderConfirmReceipt(orderId),
      );
      return TailorOrderModels.parseTimeline(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    try {
      await _dio.post<Object?>(
        ApiPaths.supportTickets,
        data: <String, dynamic>{
          'orderId': orderId,
          'subject': subject.trim(),
          'description': description.trim(),
        },
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<HandoverPinSetting> getHandoverPinSetting() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.customerHandoverPin,
      );
      return _parsePinSetting(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  }) async {
    try {
      final response = await _dio.put<Map<String, dynamic>>(
        ApiPaths.customerHandoverPin,
        data: <String, dynamic>{'requirePin': requirePin},
      );
      return _parsePinSetting(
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

  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderExtensionAnswer(orderId),
        data: <String, dynamic>{'accept': accept},
      );
      return TailorOrderModels.parseTimeline(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderTripsReschedule(orderId),
        data: <String, dynamic>{
          if (startAtUtc != null)
            'startAtUtc': startAtUtc.toUtc().toIso8601String(),
        },
      );
      return TailorOrderModels.parseOrderTracking(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orderClaims(orderId),
        data: request.toJson(),
      );
      return TailorOrderModels.parseClaimResult(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  static HandoverPinSetting _parsePinSetting(Map<String, dynamic> json) {
    final rawUpdated = json['updatedAtUtc']?.toString();
    return HandoverPinSetting(
      requirePin: json['requirePin'] != false,
      updatedAtUtc: rawUpdated != null && rawUpdated.isNotEmpty
          ? DateTime.tryParse(rawUpdated)?.toUtc()
          : null,
    );
  }
}
