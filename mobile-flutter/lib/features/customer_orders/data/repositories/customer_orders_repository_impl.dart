import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/payment_entities.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import '../datasources/customer_orders_remote_datasource.dart';

class CustomerOrdersRepositoryImpl implements CustomerOrdersRepository {
  final CustomerOrdersRemoteDatasource _remote;

  CustomerOrdersRepositoryImpl(this._remote);

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) =>
      _remote.getOrderDetail(orderId);

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) =>
      _remote.getOrderTimeline(orderId);

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      _remote.transitionOrder(orderId: orderId, request: request);

  @override
  Future<PaymentCheckout> startPayment(String orderId) =>
      _remote.startPayment(orderId);

  @override
  Future<PaymentResult> getPayment(String reference) =>
      _remote.getPayment(reference);
}
