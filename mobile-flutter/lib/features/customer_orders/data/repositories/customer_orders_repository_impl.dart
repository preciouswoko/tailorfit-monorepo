import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/handover_pin_setting.dart';
import '../../domain/entities/payment_entities.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import '../datasources/customer_orders_remote_datasource.dart';

class CustomerOrdersRepositoryImpl implements CustomerOrdersRepository {
  final CustomerOrdersRemoteDatasource _remote;

  CustomerOrdersRepositoryImpl(this._remote);

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.listMyOrders(group: group, page: page, pageSize: pageSize);

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) =>
      _remote.getOrderDetail(orderId);

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) =>
      _remote.getOrderTimeline(orderId);

  @override
  Future<OrderTracking> getOrderTracking(String orderId) =>
      _remote.getOrderTracking(orderId);

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) =>
      _remote.transitionOrder(orderId: orderId, request: request);

  @override
  Future<OrderTimeline> confirmReceipt(String orderId) =>
      _remote.confirmReceipt(orderId);

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) =>
      _remote.createSupportTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );

  @override
  Future<HandoverPinSetting> getHandoverPinSetting() =>
      _remote.getHandoverPinSetting();

  @override
  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  }) =>
      _remote.updateHandoverPinSetting(requirePin: requirePin);

  @override
  Future<PaymentCheckout> startPayment(String orderId) =>
      _remote.startPayment(orderId);

  @override
  Future<PaymentResult> getPayment(String reference) =>
      _remote.getPayment(reference);

  @override
  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  }) =>
      _remote.answerExtension(orderId: orderId, accept: accept);

  @override
  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) =>
      _remote.rescheduleTrip(orderId: orderId, startAtUtc: startAtUtc);

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      _remote.fileClaim(orderId: orderId, request: request);
}
