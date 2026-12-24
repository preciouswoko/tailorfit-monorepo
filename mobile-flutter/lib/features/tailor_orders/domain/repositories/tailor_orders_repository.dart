import 'dart:typed_data';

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

  /// Uploads a proof photo and returns its key.
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  });

  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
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
