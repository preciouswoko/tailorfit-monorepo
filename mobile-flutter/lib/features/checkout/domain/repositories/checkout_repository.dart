import '../entities/checkout_entities.dart';

abstract interface class CheckoutRepository {
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  });

  Future<FreeTripsBalance> getFreeTrips();

  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request);
}
