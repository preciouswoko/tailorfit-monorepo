import { apiRequest, queryString, type PagedResponse } from './client';

export type PayoutStatus = 'Queued' | 'Held' | 'Sending' | 'Sent' | 'Paid' | 'Failed';
export type RefundStatus = 'Queued' | 'Sending' | 'Pending' | 'Processed' | 'Failed';
export type PricingScope = 'Global' | 'Customer' | 'Tailor' | 'Rider';
export type BroadcastTarget = 'All' | 'Customer' | 'Tailor' | 'Rider' | 'Admin';

export const PAYOUT_STATUSES: PayoutStatus[] = ['Queued', 'Held', 'Sending', 'Sent', 'Paid', 'Failed'];
export const REFUND_STATUSES: RefundStatus[] = ['Queued', 'Sending', 'Pending', 'Processed', 'Failed'];
export const PRICING_SCOPES: PricingScope[] = ['Global', 'Customer', 'Tailor', 'Rider'];

/** Payout.MaxReasonLength on the API (hold and resume). */
export const PAYOUT_REASON_MAX = 300;
/** Refund.MaxReasonLength on the API (issue and retry). */
export const REFUND_REASON_MAX = 500;
/** PayoutControl.MaxReasonLength on the API (freeze and advance). */
export const CONTROL_REASON_MAX = 500;
/** PricingRule.MaxReasonLength on the API. */
export const PRICING_REASON_MAX = 500;
/** BroadcastNotification limits on the API. */
export const BROADCAST_TITLE_MAX = 120;
export const BROADCAST_BODY_MAX = 1000;

export interface PayoutTotals {
  pendingMinor: number;
  pendingCount: number;
}

export interface MoneySummary {
  currency: string;
  escrowHeldMinor: number;
  ordersHoldingEscrow: number;
  tailorPayouts: PayoutTotals;
  riderPayouts: PayoutTotals;
  heldPayouts: number;
  failedPayouts: number;
  refundedLast30DaysMinor: number;
  refundsLast30Days: number;
  refundsInFlight: number;
  failedRefunds: number;
  payoutsFrozen: boolean;
  generatedAtUtc: string;
}

export interface Payout {
  payoutId: string;
  userId: string;
  kind: 'Tailor' | 'Rider';
  orderId: string;
  tripId: string | null;
  amountMinor: number;
  currency: string;
  status: PayoutStatus;
  blockedReason: string | null;
  holdReason: string | null;
  failureReason: string | null;
  attempts: number;
  createdAtUtc: string;
  sentAtUtc: string | null;
  paidAtUtc: string | null;
  purpose: 'TailorAdvance' | 'TailorBalance' | 'TripPay' | 'TripChargeReturn';
}

export interface Refund {
  refundId: string;
  orderId: string;
  paymentReference: string;
  kind: 'Cancellation' | 'Admin' | 'ExtrasBuffer';
  amountMinor: number;
  taxMinor: number;
  currency: string;
  status: RefundStatus;
  reason: string;
  failureReason: string | null;
  createdAtUtc: string;
  processedAtUtc: string | null;
}

export interface PayoutFreeze {
  frozen: boolean;
  reason: string | null;
  changedByUserId: string | null;
  changedAtUtc: string | null;
}

export interface TailorAdvance {
  percent: number;
  changedByUserId: string | null;
  changedAtUtc: string | null;
}

export interface PricingRule {
  ruleId: string;
  scope: PricingScope;
  subjectUserId: string | null;
  commissionBps: number | null;
  riderFeePerLegMinor: number | null;
  riderCommissionBps: number | null;
  currency: string;
  effectiveFromUtc: string;
  reason: string;
  createdByUserId: string;
  createdAtUtc: string;
  retiredAtUtc: string | null;
  retiredByUserId: string | null;
  retiredReason: string | null;
  customerServiceFeeBps: number | null;
}

export interface CreatePricingRuleRequest {
  scope: PricingScope;
  subjectUserId: string | null;
  commissionBps: number | null;
  riderFeePerLegMinor: number | null;
  riderCommissionBps: number | null;
  customerServiceFeeBps: number | null;
  effectiveFromUtc: string | null;
  reason: string;
}

export interface BroadcastRequest {
  targetRole: BroadcastTarget;
  title: string;
  body: string;
  sendEmail: boolean;
}

export interface BroadcastResult {
  dispatched: boolean;
  targetRole: BroadcastTarget;
  title: string;
  sendEmail: boolean;
}

export interface ListQuery {
  status?: string;
  page?: number;
  pageSize?: number;
}

const post = (body: unknown): RequestInit => ({ method: 'POST', body: JSON.stringify(body) });
const put = (body: unknown): RequestInit => ({ method: 'PUT', body: JSON.stringify(body) });

export function fetchMoneySummary(): Promise<MoneySummary> {
  return apiRequest<MoneySummary>('/api/admin/payments/summary');
}

export function fetchPayouts(query: ListQuery & { userId?: string }): Promise<PagedResponse<Payout>> {
  return apiRequest<PagedResponse<Payout>>(`/api/admin/payouts${queryString({ ...query })}`);
}

export function holdPayout(payoutId: string, reason: string): Promise<Payout> {
  return apiRequest<Payout>(`/api/admin/payouts/${encodeURIComponent(payoutId)}/hold`, post({ reason }));
}

export function resumePayout(payoutId: string, reason: string): Promise<Payout> {
  return apiRequest<Payout>(`/api/admin/payouts/${encodeURIComponent(payoutId)}/resume`, post({ reason }));
}

export function fetchRefunds(query: ListQuery & { orderId?: string }): Promise<PagedResponse<Refund>> {
  return apiRequest<PagedResponse<Refund>>(`/api/admin/refunds${queryString({ ...query })}`);
}

/** Leave amountMinor null to return everything still held for the order. */
export function issueRefund(orderId: string, amountMinor: number | null, reason: string): Promise<Refund> {
  return apiRequest<Refund>(
    `/api/admin/payments/orders/${encodeURIComponent(orderId)}/refunds`,
    post({ amountMinor, reason }),
  );
}

export function retryRefund(refundId: string, reason: string): Promise<Refund> {
  return apiRequest<Refund>(`/api/admin/refunds/${encodeURIComponent(refundId)}/retry`, post({ reason }));
}

export function fetchPayoutFreeze(): Promise<PayoutFreeze> {
  return apiRequest<PayoutFreeze>('/api/admin/payouts/freeze');
}

export function setPayoutFreeze(frozen: boolean, reason: string): Promise<PayoutFreeze> {
  return apiRequest<PayoutFreeze>('/api/admin/payouts/freeze', put({ frozen, reason }));
}

export function fetchTailorAdvance(): Promise<TailorAdvance> {
  return apiRequest<TailorAdvance>('/api/admin/payouts/tailor-advance');
}

export function setTailorAdvance(percent: number, reason: string): Promise<TailorAdvance> {
  return apiRequest<TailorAdvance>('/api/admin/payouts/tailor-advance', put({ percent, reason }));
}

export function fetchPricingRules(query: {
  scope?: string;
  subjectUserId?: string;
  page?: number;
  pageSize?: number;
}): Promise<PagedResponse<PricingRule>> {
  return apiRequest<PagedResponse<PricingRule>>(`/api/admin/pricing/rules${queryString({ ...query })}`);
}

export function createPricingRule(request: CreatePricingRuleRequest): Promise<PricingRule> {
  return apiRequest<PricingRule>('/api/admin/pricing/rules', post(request));
}

export function retirePricingRule(ruleId: string, reason: string): Promise<PricingRule> {
  return apiRequest<PricingRule>(`/api/admin/pricing/rules/${encodeURIComponent(ruleId)}/retire`, post({ reason }));
}

export function sendBroadcast(request: BroadcastRequest): Promise<BroadcastResult> {
  return apiRequest<BroadcastResult>('/api/notifications/broadcast', post(request));
}
