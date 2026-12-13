import '../entities/checkout_entities.dart';

abstract interface class CheckoutRepository {
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  });

  Future<FreeTripsBalance> getFreeTrips();

  Future<List<AvailableRider>> getAvailableRiders({String? city});

  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request);
}
