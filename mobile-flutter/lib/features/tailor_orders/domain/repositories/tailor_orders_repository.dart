import '../entities/tailor_order_entities.dart';

abstract class TailorOrdersRepository {
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  });

  Future<OrderDetail> getOrderDetail(String orderId);

  Future<OrderTimeline> getOrderTimeline(String orderId);

  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  });

  Future<OrderTracking> getOrderTracking(String orderId);

  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  });

  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  });
}
