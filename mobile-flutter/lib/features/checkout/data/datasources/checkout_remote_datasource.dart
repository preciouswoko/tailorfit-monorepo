import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/checkout_entities.dart';
import '../models/checkout_models.dart';

class CheckoutRemoteDatasource {
  static const String tooManyWaitingOrdersMessage =
      'You have too many orders waiting. Pay for or cancel one first.';
  static const String deliveryPricingUnavailableMessage =
      "Delivery can't be priced right now. You can try again or collect from the tailor instead.";

  final Dio _dio;

  CheckoutRemoteDatasource(this._dio);

  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) async {
    final dioCancelToken = CancelToken();
    cancelToken?.onCancel(() {
      if (!dioCancelToken.isCancelled) {
        dioCancelToken.cancel('Superseded by newer quote request');
      }
    });

    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.ordersQuote,
        data: request.toJson(),
        cancelToken: dioCancelToken,
      );
      return CheckoutModels.parseOrderCharges(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      if (error.type == DioExceptionType.cancel) {
        throw const CheckoutCancelledException();
      }
      if (error.response?.statusCode == 503) {
        throw const ServerFailure(deliveryPricingUnavailableMessage, 503);
      }
      throw DioErrorMapper.map(error);
    }
  }

  Future<FreeTripsBalance> getFreeTrips() async {
    try {
      final response = await _dio.get<Map<String, dynamic>>(
        ApiPaths.pricingMeFreeTrips,
      );
      return CheckoutModels.parseFreeTripsBalance(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<List<AvailableRider>> getAvailableRiders({String? city}) async {
    try {
      final trimmedCity = city?.trim();
      final response = await _dio.get<List<dynamic>>(
        ApiPaths.ridersAvailable,
        queryParameters: (trimmedCity != null && trimmedCity.isNotEmpty)
            ? <String, dynamic>{'city': trimmedCity}
            : null,
      );
      final raw = response.data ?? const <dynamic>[];
      return raw
          .whereType<Map>()
          .map(
            (e) => CheckoutModels.parseAvailableRider(
              Map<String, dynamic>.from(e),
            ),
          )
          .toList();
    } on DioException catch (error) {
      throw DioErrorMapper.map(error);
    }
  }

  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.orders,
        data: request.toJson(),
      );
      return CheckoutModels.parseCustomerOrderDetail(
        Map<String, dynamic>.from(response.data ?? const {}),
      );
    } on DioException catch (error) {
      final status = error.response?.statusCode;
      if (status == 409) {
        throw const ConflictFailure(tooManyWaitingOrdersMessage);
      }
      if (status == 503) {
        throw const ServerFailure(deliveryPricingUnavailableMessage, 503);
      }
      throw DioErrorMapper.map(error);
    }
  }
}
