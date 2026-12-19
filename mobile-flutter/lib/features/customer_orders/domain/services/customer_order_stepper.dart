import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

enum CustomerStepState {
  completed,
  current,
  upcoming,
}

enum CustomerOrderStepId {
  placed,
  accepted,
  paid,
  materialPickup,
  materialReceived,
  timelineIssued,
  beingMade,
  readyForPickup,
  outForDelivery,
  delivered,
  completed,
}

class CustomerOrderStep {
  final CustomerOrderStepId id;
  final String label;
  final String? detail;
  final CustomerStepState state;

  const CustomerOrderStep({
    required this.id,
    required this.label,
    this.detail,
    required this.state,
  });
}

enum CustomerOrderBannerKind {
  cancelled,
  disputed,
  rework,
}

class CustomerOrderBanner {
  final CustomerOrderBannerKind kind;
  final String title;
  final String? reason;

  const CustomerOrderBanner({
    required this.kind,
    required this.title,
    this.reason,
  });
}

class CustomerOrderStepperModel {
  final List<CustomerOrderStep> steps;
  final CustomerOrderBanner? banner;

  const CustomerOrderStepperModel({
    required this.steps,
    this.banner,
  });
}

/// Customer-friendly status label for order list cards and headers.
String customerOrderStatusLabel(
  OrderStatus status, {
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
}) {
  return switch (status) {
    OrderStatus.placed => 'Order placed',
    OrderStatus.accepted => 'Accepted by tailor',
    OrderStatus.paid => 'Paid',
    OrderStatus.materialPickup => 'Fabric collection',
    OrderStatus.materialReceived => 'Fabric with tailor',
    OrderStatus.timelineIssued => 'Date set',
    OrderStatus.cutting => 'Being made · Cutting',
    OrderStatus.sewing => 'Being made · Sewing',
    OrderStatus.fittingQc => 'Being made · Fitting and QC',
    OrderStatus.readyForPickup => 'Ready',
    OrderStatus.outForDelivery => 'On the way',
    OrderStatus.delivered =>
      deliveryMethod == DeliveryMethod.selfPickup ? 'Collected' : 'Delivered',
    OrderStatus.completed => 'Completed',
    OrderStatus.cancelled => 'Cancelled',
    OrderStatus.disputed => 'On hold',
    OrderStatus.rework => 'Changes requested',
  };
}

/// Builds the customer progress stepper and any exception banner (`Cancelled`,
/// `Disputed`, `Rework`) from an order's current status and event history.
CustomerOrderStepperModel buildCustomerOrderSteps(CustomerOrderDetail detail) {
  final isSelfPickup = detail.deliveryMethod == DeliveryMethod.selfPickup;
  final showMaterialSteps = detail.requiresMaterialPickup && !isSelfPickup;

  final orderedIds = <CustomerOrderStepId>[
    CustomerOrderStepId.placed,
    CustomerOrderStepId.accepted,
    CustomerOrderStepId.paid,
    if (showMaterialSteps) ...[
      CustomerOrderStepId.materialPickup,
      CustomerOrderStepId.materialReceived,
    ],
    CustomerOrderStepId.timelineIssued,
    CustomerOrderStepId.beingMade,
    CustomerOrderStepId.readyForPickup,
    if (!isSelfPickup) CustomerOrderStepId.outForDelivery,
    CustomerOrderStepId.delivered,
    CustomerOrderStepId.completed,
  ];

  final banner = _extractBanner(detail.status, detail.events);
  final activeStepId = _stepIdForStatus(detail.status) ??
      _lastReachedStepId(detail.events, orderedIds) ??
      CustomerOrderStepId.placed;
  final activeIndex = orderedIds.indexOf(activeStepId);

  final makingSubStep = switch (detail.status) {
    OrderStatus.cutting => 'Cutting',
    OrderStatus.sewing => 'Sewing',
    OrderStatus.fittingQc => 'Fitting and QC',
    _ => null,
  };

  final exceptions = detail.exceptions;
  final completionText = detail.completionDate != null
      ? (exceptions != null &&
              exceptions.hasMovedCompletionDate(detail.completionDate)
          ? '${_formatDate(detail.completionDate!)} · Originally ${_formatDate(exceptions.originalCompletionDate!)}'
          : _formatDate(detail.completionDate!))
      : null;

  final steps = <CustomerOrderStep>[];
  for (var i = 0; i < orderedIds.length; i++) {
    final id = orderedIds[i];
    final CustomerStepState stepState;
    if (detail.status == OrderStatus.completed) {
      stepState = CustomerStepState.completed;
    } else if (banner != null) {
      stepState = i <= activeIndex
          ? CustomerStepState.completed
          : CustomerStepState.upcoming;
    } else if (i < activeIndex) {
      stepState = CustomerStepState.completed;
    } else if (i == activeIndex) {
      stepState = CustomerStepState.current;
    } else {
      stepState = CustomerStepState.upcoming;
    }

    final (label, stepDetail) = switch (id) {
      CustomerOrderStepId.placed => ('Order placed', null),
      CustomerOrderStepId.accepted => ('Accepted by tailor', null),
      CustomerOrderStepId.paid => ('Paid', null),
      CustomerOrderStepId.materialPickup => ('Fabric collected', null),
      CustomerOrderStepId.materialReceived => ('Fabric with tailor', null),
      CustomerOrderStepId.timelineIssued => ('Date set', completionText),
      CustomerOrderStepId.beingMade => ('Being made', makingSubStep),
      CustomerOrderStepId.readyForPickup => ('Ready', null),
      CustomerOrderStepId.outForDelivery => ('On the way', null),
      CustomerOrderStepId.delivered => (
          isSelfPickup ? 'Collected' : 'Delivered',
          null,
        ),
      CustomerOrderStepId.completed => ('Completed', null),
    };

    steps.add(
      CustomerOrderStep(
        id: id,
        label: label,
        detail: stepDetail,
        state: stepState,
      ),
    );
  }

  return CustomerOrderStepperModel(steps: steps, banner: banner);
}

CustomerOrderBanner? _extractBanner(
  OrderStatus status,
  List<OrderEvent> events,
) {
  final kind = switch (status) {
    OrderStatus.cancelled => CustomerOrderBannerKind.cancelled,
    OrderStatus.disputed => CustomerOrderBannerKind.disputed,
    OrderStatus.rework => CustomerOrderBannerKind.rework,
    _ => null,
  };
  if (kind == null) return null;

  String? latestReason;
  for (final event in events.reversed) {
    if (event.toStatus == status &&
        event.reason != null &&
        event.reason!.trim().isNotEmpty) {
      latestReason = event.reason!.trim();
      break;
    }
  }

  final title = switch (kind) {
    CustomerOrderBannerKind.cancelled => 'Order cancelled',
    CustomerOrderBannerKind.disputed => 'On hold, our team is looking into it',
    CustomerOrderBannerKind.rework => 'Back with the tailor for changes',
  };

  return CustomerOrderBanner(kind: kind, title: title, reason: latestReason);
}

CustomerOrderStepId? _stepIdForStatus(OrderStatus status) {
  return switch (status) {
    OrderStatus.placed => CustomerOrderStepId.placed,
    OrderStatus.accepted => CustomerOrderStepId.accepted,
    OrderStatus.paid => CustomerOrderStepId.paid,
    OrderStatus.materialPickup => CustomerOrderStepId.materialPickup,
    OrderStatus.materialReceived => CustomerOrderStepId.materialReceived,
    OrderStatus.timelineIssued => CustomerOrderStepId.timelineIssued,
    OrderStatus.cutting ||
    OrderStatus.sewing ||
    OrderStatus.fittingQc =>
      CustomerOrderStepId.beingMade,
    OrderStatus.readyForPickup => CustomerOrderStepId.readyForPickup,
    OrderStatus.outForDelivery => CustomerOrderStepId.outForDelivery,
    OrderStatus.delivered => CustomerOrderStepId.delivered,
    OrderStatus.completed => CustomerOrderStepId.completed,
    OrderStatus.cancelled || OrderStatus.disputed || OrderStatus.rework => null,
  };
}

CustomerOrderStepId? _lastReachedStepId(
  List<OrderEvent> events,
  List<CustomerOrderStepId> orderedIds,
) {
  var highest = -1;
  for (final event in events) {
    final step = _stepIdForStatus(event.toStatus);
    if (step == null) continue;
    final idx = orderedIds.indexOf(step);
    if (idx > highest) highest = idx;
  }
  return highest >= 0 ? orderedIds[highest] : null;
}

String _formatDate(DateTime date) {
  const months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];
  return '${date.day} ${months[date.month - 1]} ${date.year}';
}
