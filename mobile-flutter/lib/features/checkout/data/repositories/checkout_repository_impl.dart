import '../../domain/entities/checkout_entities.dart';
import '../../domain/repositories/checkout_repository.dart';
import '../datasources/checkout_remote_datasource.dart';

class CheckoutRepositoryImpl implements CheckoutRepository {
  final CheckoutRemoteDatasource _remote;

  CheckoutRepositoryImpl(this._remote);

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) =>
      _remote.quoteOrder(request, cancelToken: cancelToken);

  @override
  Future<FreeTripsBalance> getFreeTrips() => _remote.getFreeTrips();

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) =>
      _remote.getAvailableRiders(city: city);

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) =>
      _remote.placeOrder(request);
}
