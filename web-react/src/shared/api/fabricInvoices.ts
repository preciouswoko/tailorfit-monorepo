import { apiRequest, queryString, type PagedResponse } from './client';

export type FabricInvoiceStatus = 'Unpaid' | 'Paid' | 'Waived';
export type LiableParty = 'Tailor' | 'Rider';

export const FABRIC_INVOICE_STATUSES: FabricInvoiceStatus[] = ['Unpaid', 'Paid', 'Waived'];

/** FabricDamageInvoice limits on the API. */
export const FABRIC_INVOICE_REASON_MAX = 1000;
export const FABRIC_PAYMENT_REFERENCE_MAX = 100;
export const FABRIC_INVOICE_DEFAULT_DUE_DAYS = 14;
export const FABRIC_INVOICE_MAX_DUE_DAYS = 90;
/** PayoutActionRequest.reason in the contract (waive). */
export const FABRIC_WAIVE_REASON_MAX = 500;

/** Order statuses an invoice can be raised on: a dispute is open or was settled. */
export const INVOICEABLE_ORDER_STATUSES = ['Disputed', 'Rework', 'Completed', 'Cancelled'];

export interface FabricInvoice {
  invoiceId: string;
  orderId: string;
  userId: string;
  liableParty: LiableParty;
  tripId: string | null;
  amountMinor: number;
  paidMinor: number;
  outstandingMinor: number;
  currency: string;
  status: FabricInvoiceStatus;
  reason: string;
  agreementVersion: string;
  agreementAcceptedAtUtc: string;
  issuedAtUtc: string;
  dueAtUtc: string;
  paymentReference: string | null;
  settledAtUtc: string | null;
  waiveReason: string | null;
}

export interface FabricCustodyTrip {
  tripId: string;
  kind: 'MaterialPickup' | 'Delivery' | 'Return' | 'FabricReturn' | (string & {});
  status: string;
  riderUserId: string | null;
  pickedUpAtUtc: string | null;
  droppedOffAtUtc: string | null;
  /** Every rider who held the goods, in order, when they passed from one to another. */
  holderUserIds?: string[] | null;
}

export interface FabricCustody {
  orderId: string;
  orderStatus: string;
  tailorUserId: string;
  trips: FabricCustodyTrip[];
  invoices: FabricInvoice[];
}

export interface IssueFabricInvoiceRequest {
  liableParty: LiableParty;
  tripId: string | null;
  amountMinor: number;
  reason: string;
  dueInDays: number;
  /** Which rider is at fault, when more than one held the goods on the trip. */
  riderUserId?: string;
}

export interface FabricInvoiceQuery {
  status?: string;
  orderId?: string;
  userId?: string;
  page?: number;
  pageSize?: number;
}

const post = (body: unknown): RequestInit => ({ method: 'POST', body: JSON.stringify(body) });

export function fetchFabricInvoices(query: FabricInvoiceQuery): Promise<PagedResponse<FabricInvoice>> {
  return apiRequest<PagedResponse<FabricInvoice>>(`/api/admin/fabric-invoices${queryString({ ...query })}`);
}

export function fetchFabricCustody(orderId: string): Promise<FabricCustody> {
  return apiRequest<FabricCustody>(`/api/admin/orders/${encodeURIComponent(orderId)}/fabric-custody`);
}

export function issueFabricInvoice(orderId: string, request: IssueFabricInvoiceRequest): Promise<FabricInvoice> {
  return apiRequest<FabricInvoice>(`/api/admin/orders/${encodeURIComponent(orderId)}/fabric-invoices`, post(request));
}

export function recordFabricInvoicePayment(
  invoiceId: string,
  amountMinor: number,
  reference: string,
): Promise<FabricInvoice> {
  return apiRequest<FabricInvoice>(
    `/api/admin/fabric-invoices/${encodeURIComponent(invoiceId)}/payments`,
    post({ amountMinor, reference }),
  );
}

export function waiveFabricInvoice(invoiceId: string, reason: string): Promise<FabricInvoice> {
  return apiRequest<FabricInvoice>(`/api/admin/fabric-invoices/${encodeURIComponent(invoiceId)}/waive`, post({ reason }));
}
