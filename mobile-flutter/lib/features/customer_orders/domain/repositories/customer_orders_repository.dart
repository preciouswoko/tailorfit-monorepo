import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../entities/payment_entities.dart';

abstract interface class CustomerOrdersRepository {
  Future<CustomerOrderDetail> getOrderDetail(String orderId);

  Future<OrderTimeline> getOrderTimeline(String orderId);

  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  });

  Future<PaymentCheckout> startPayment(String orderId);

  Future<PaymentResult> getPayment(String reference);
}
