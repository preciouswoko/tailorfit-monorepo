import 'dart:typed_data';

import '../../domain/entities/tailor_order_entities.dart';
import '../../domain/repositories/tailor_orders_repository.dart';
import '../datasources/tailor_orders_remote_datasource.dart';

class TailorOrdersRepositoryImpl implements TailorOrdersRepository {
  final TailorOrdersRemoteDatasource _remote;

  TailorOrdersRepositoryImpl(this._remote);

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.listMyOrders(group: group, page: page, pageSize: pageSize);

  @override
  Future<OrderDetail> getOrderDetail(String orderId) =>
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
  Future<String> uploadPhoto({
    required String orderId,
    required OrderPhotoKind kind,
    required Uint8List bytes,
    required String contentType,
  }) =>
      _remote.uploadPhoto(
        orderId: orderId,
        kind: kind,
        bytes: bytes,
        contentType: contentType,
      );

  @override
  Future<OrderTimeline> addFabricReturnPhoto({
    required String orderId,
    required String photoKey,
  }) =>
      _remote.addFabricReturnPhoto(orderId: orderId, photoKey: photoKey);

  @override
  Future<OrderTracking> getOrderTracking(String orderId) =>
      _remote.getOrderTracking(orderId);

  @override
  Future<OrderTimeline> requestExtension({
    required String orderId,
    required DateTime newCompletionDate,
    required String reason,
  }) =>
      _remote.requestExtension(
        orderId: orderId,
        newCompletionDate: newCompletionDate,
        reason: reason,
      );

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      _remote.fileClaim(orderId: orderId, request: request);
}
