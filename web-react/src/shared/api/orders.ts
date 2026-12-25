import { apiRequest, queryString, type PagedResponse } from './client';
import type { Payout, Refund } from './money';

export type OrderStatus =
  | 'Placed'
  | 'Accepted'
  | 'Paid'
  | 'MaterialPickup'
  | 'MaterialReceived'
  | 'TimelineIssued'
  | 'Cutting'
  | 'Sewing'
  | 'FittingQC'
  | 'ReadyForPickup'
  | 'OutForDelivery'
  | 'Delivered'
  | 'Completed'
  | 'Cancelled'
  | 'Disputed'
  | 'Rework';

export type OrderGroup = 'InProgress' | 'Completed' | 'Cancelled';

export const ORDER_STATUSES: OrderStatus[] = [
  'Placed',
  'Accepted',
  'Paid',
  'MaterialPickup',
  'MaterialReceived',
  'TimelineIssued',
  'Cutting',
  'Sewing',
  'FittingQC',
  'ReadyForPickup',
  'OutForDelivery',
  'Delivered',
  'Completed',
  'Cancelled',
  'Disputed',
  'Rework',
];

/** Plain-language names for each stage, as operations say them. */
export const STATUS_LABELS: Record<OrderStatus, string> = {
  Placed: 'Placed',
  Accepted: 'Accepted',
  Paid: 'Paid',
  MaterialPickup: 'Fabric pickup',
  MaterialReceived: 'Fabric with tailor',
  TimelineIssued: 'Date set',
  Cutting: 'Cutting',
  Sewing: 'Sewing',
  FittingQC: 'Fitting and QC',
  ReadyForPickup: 'Ready',
  OutForDelivery: 'Out for delivery',
  Delivered: 'Delivered',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
  Disputed: 'Disputed',
  Rework: 'Rework',
};

/** Order.MaxReasonLength on the API. */
export const ORDER_REASON_MAX = 500;
/** ReassignTripRequest reason limit on the API (DeliveryLeg.MaxReasonLength). */
export const TRIP_REASON_MAX = 500;

export interface AdminOrderParty {
  userId: string;
  fullName: string | null;
}

export interface AdminOrderContact extends AdminOrderParty {
  email: string | null;
  phoneNumber: string | null;
}

export interface AdminOrderSummary {
  orderId: string;
  title: string;
  status: OrderStatus;
  group: OrderGroup;
  statusBeforeDispute: OrderStatus | null;
  customer: AdminOrderParty;
  tailor: AdminOrderParty;
  riders: AdminOrderParty[];
  priceMinor: number;
  totalMinor: number;
  currency: string;
  deliveryMethod: 'Delivery' | 'SelfPickup';
  placedAtUtc: string;
  updatedAtUtc: string;
}

export interface OrderEvent {
  sequence: number;
  fromStatus: OrderStatus | null;
  toStatus: OrderStatus;
  actor: 'Customer' | 'Tailor' | 'Rider' | 'Admin' | 'System';
  reason: string | null;
  occurredAtUtc: string;
  /** The rider's first name when a rider's handover moved the order. */
  actorName?: string | null;
}

export interface OrderAddress {
  line: string | null;
  city: string | null;
  region: string | null;
  countryCode: string | null;
  postalCode: string | null;
  phoneNumber: string | null;
  directions: string | null;
}

export interface OrderChargeLine {
  kind: 'Garment' | 'Delivery' | 'ServiceFee' | 'DeliveryExtras' | 'Discount';
  amountMinor: number;
  taxMinor: number;
}

export interface OrderCharges {
  lines: OrderChargeLine[];
  totalMinor: number;
  taxMinor: number;
  currency: string;
  voucherCode: string | null;
}

export interface CompletionExtension {
  previousDate: string;
  requestedDate: string;
  reason: string;
  requestedAtUtc: string;
  status: 'Pending' | 'Accepted' | 'Rejected' | 'Lapsed' | (string & {});
  answeredAtUtc: string | null;
}

/** The customer's fabric going home after a cancellation. */
export interface FabricReturn {
  dueAtUtc: string;
  photoNeeded: boolean;
  collectedAtUtc: string | null;
  closedAtUtc: string | null;
  payoutsPaused: boolean | null;
}

export type OrderPhotoKind = 'Ready' | 'FabricReturn';

/** A photo the tailor took as proof. The link is null once the photo was deleted. */
export interface OrderPhoto {
  kind: OrderPhotoKind | (string & {});
  takenAtUtc: string;
  url: string | null;
}

export interface UnusualMeasurement {
  field: string;
  valueCm: number;
  usualMinCm: number;
  usualMaxCm: number;
}

export interface OrderExceptions {
  originalCompletionDate: string | null;
  extension: CompletionExtension | null;
  canRequestExtension: boolean;
  lateSinceUtc: string | null;
  remakesUsed: number;
  remakesLeft: number;
  remakeAllowedUntilUtc: string | null;
  cancelledForLateTailor: boolean;
  remakeDueDate: string | null;
  /** Marked ready only after the order was late. */
  finishedLate: boolean;
  fabricReturn: FabricReturn | null;
}

export interface OrderDetail {
  orderId: string;
  title: string;
  status: OrderStatus;
  group: OrderGroup;
  priceMinor: number;
  currency: string;
  requiresMaterialPickup: boolean;
  completionDate: string | null;
  nextActions: OrderStatus[];
  events: OrderEvent[];
  measurements?: { isEstimate?: boolean; values?: Record<string, number | null>; unusual?: UnusualMeasurement[] | null } | null;
  designId: string | null;
  tailorId: string;
  placedAtUtc: string;
  notes: string | null;
  deliveryAddress: OrderAddress | null;
  materialPickupAddress: OrderAddress | null;
  charges: OrderCharges | null;
  deliveryMethod: 'Delivery' | 'SelfPickup';
  cancellationTermsAcceptedAtUtc: string | null;
  /** When an admin confirmed that a wrong body scan caused a remake. */
  scanFaultAtUtc?: string | null;
}

/** What the timeline endpoint adds to the order. */
export interface OrderTimeline {
  exceptions: OrderExceptions | null;
  photos: OrderPhoto[] | null;
}

export interface AdminOrderDetail {
  order: OrderDetail;
  statusBeforeDispute: OrderStatus | null;
  customer: AdminOrderContact;
  tailor: AdminOrderContact;
  riders: AdminOrderContact[];
}

export interface TripHandover {
  stage: string;
  recordedAtUtc: string;
  photoUrl: string | null;
  riderUserId?: string | null;
  /** On a transfer, the rider who gave the goods. */
  fromRiderUserId?: string | null;
}

export interface AdminTrip {
  tripId: string;
  orderId: string;
  kind: 'MaterialPickup' | 'Delivery' | 'Return' | 'FabricReturn' | (string & {});
  status: string;
  fromArea: string;
  toArea: string;
  distanceMeters: number;
  feeMinor: number;
  riderPayMinor: number | null;
  currency: string;
  riderId: string | null;
  riderUserId: string | null;
  createdAtUtc: string;
  assignedAtUtc: string | null;
  completedAtUtc: string | null;
  cancelledAtUtc: string | null;
  pickedUpAtUtc: string | null;
  handoverLockedUntilUtc: string | null;
  handovers: TripHandover[] | null;
  /** The rider who still has the goods although the trip is someone else's now. */
  goodsWithRiderUserId?: string | null;
}

export interface OrderPayment {
  paymentId: string;
  reference: string;
  provider: string;
  status: 'Pending' | 'Succeeded' | 'Failed';
  amountMinor: number;
  currency: string;
  failureReason: string | null;
  createdAtUtc: string;
  paidAtUtc: string | null;
}

export interface OrderMoney {
  orderId: string;
  orderStatus: string;
  priceMinor: number;
  totalMinor: number;
  taxMinor: number;
  escrowBalanceMinor: number;
  payments: OrderPayment[];
  payouts: Payout[] | null;
  refunds: Refund[] | null;
}

export interface AdminOrderQuery {
  status?: string;
  group?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

const post = (body: unknown): RequestInit => ({ method: 'POST', body: JSON.stringify(body) });

export function fetchAdminOrders(query: AdminOrderQuery): Promise<PagedResponse<AdminOrderSummary>> {
  return apiRequest<PagedResponse<AdminOrderSummary>>(`/api/admin/orders${queryString({ ...query })}`);
}

export function fetchAdminOrder(orderId: string): Promise<AdminOrderDetail> {
  return apiRequest<AdminOrderDetail>(`/api/admin/orders/${encodeURIComponent(orderId)}`, { cache: 'no-store' });
}

/** Deadlines, the fabric return and the tailor's photos, which come with the timeline and not the order. */
export function fetchOrderTimeline(orderId: string): Promise<OrderTimeline> {
  return apiRequest<OrderTimeline>(`/api/orders/${encodeURIComponent(orderId)}/timeline`, { cache: 'no-store' });
}

/** Pauses the tailor's payouts until the fabric is collected, or closes a return that was settled another way. */
export function changeFabricReturn(orderId: string, action: 'PausePayouts' | 'Close', reason: string): Promise<OrderTimeline> {
  return apiRequest<OrderTimeline>(`/api/admin/orders/${encodeURIComponent(orderId)}/fabric-return`, post({ action, reason }));
}

export const SCAN_FAULT_REASON_MAX = 300;

export interface ScanFault {
  orderId: string;
  scannedCm: number;
  offByCm: number;
  toleranceCm: number;
  givenBackMinor: number;
}

/** Records that a wrong body scan caused a remake. The API refuses it when the scan was close enough. */
export function confirmScanFault(orderId: string, measurement: string, actualCm: number, reason: string): Promise<ScanFault> {
  return apiRequest<ScanFault>(`/api/admin/orders/${encodeURIComponent(orderId)}/scan-fault`, post({ measurement, actualCm, reason }));
}

/** An admin moves the order. The API audit-logs every admin move with its reason. */
export function moveOrder(orderId: string, to: OrderStatus, reason: string, completionDate?: string): Promise<unknown> {
  const payload = completionDate ? { to, reason, completionDate } : { to, reason };
  return apiRequest(`/api/orders/${encodeURIComponent(orderId)}/transitions`, post(payload));
}

export function fetchAdminTrip(tripId: string): Promise<AdminTrip> {
  return apiRequest<AdminTrip>(`/api/admin/dispatch/trips/${encodeURIComponent(tripId)}`, { cache: 'no-store' });
}

/**
 * Handover photo links are short-lived and only signed on the single-trip endpoint,
 * so each trip (at most 2 per order) is loaded in full after listing.
 */
export async function fetchOrderTrips(orderId: string): Promise<PagedResponse<AdminTrip>> {
  const page = await apiRequest<PagedResponse<AdminTrip>>(
    `/api/admin/dispatch/trips${queryString({ orderId, pageSize: 10 })}`,
    { cache: 'no-store' },
  );
  if (page.items.length === 0) return page;
  const items = await Promise.all(
    page.items.map((trip) => fetchAdminTrip(trip.tripId).catch(() => trip)),
  );
  return { ...page, items };
}

/** Moves a trip to a named rider, or back to dispatch to find the next one when riderId is empty. Audit-logged. */
export function reassignTrip(
  tripId: string,
  request: { riderId: string | null; reason: string; goodsAlreadyPassed: boolean },
): Promise<AdminTrip> {
  return apiRequest<AdminTrip>(`/api/admin/dispatch/trips/${encodeURIComponent(tripId)}/reassign`, post(request));
}

export function fetchOrderMoney(orderId: string): Promise<OrderMoney> {
  return apiRequest<OrderMoney>(`/api/admin/payments/orders/${encodeURIComponent(orderId)}`);
}
