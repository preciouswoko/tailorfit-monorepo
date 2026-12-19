import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../entities/handover_pin_setting.dart';
import '../entities/payment_entities.dart';

abstract interface class CustomerOrdersRepository {
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  });

  Future<CustomerOrderDetail> getOrderDetail(String orderId);

  Future<OrderTimeline> getOrderTimeline(String orderId);

  Future<OrderTracking> getOrderTracking(String orderId);

  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  });

  Future<OrderTimeline> confirmReceipt(String orderId);

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  });

  Future<HandoverPinSetting> getHandoverPinSetting();

  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  });

  Future<PaymentCheckout> startPayment(String orderId);

  Future<PaymentResult> getPayment(String reference);

  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  });

  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  });

  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  });
}
