import { apiRequest, queryString, type PagedResponse } from './client';

/** Voucher and VoucherCode limits on the API. */
export const VOUCHER_CODE_PATTERN = /^[A-Za-z0-9-]{4,20}$/;
export const VOUCHER_CODE_MAX = 20;
export const VOUCHER_DESCRIPTION_MAX = 120;
export const VOUCHER_USES_PER_CUSTOMER_MAX = 100;

export type VoucherKind = 'Percent' | 'Amount';

export interface Voucher {
  voucherId: string;
  code: string;
  description: string;
  kind: VoucherKind;
  percentBps: number | null;
  amountMinor: number | null;
  maxDiscountMinor: number | null;
  minOrderMinor: number;
  currency: string;
  startsAtUtc: string;
  expiresAtUtc: string | null;
  maxUses: number | null;
  maxUsesPerCustomer: number;
  listed: boolean;
  uses: number;
  discountGivenMinor: number;
  reason: string;
  createdByUserId: string;
  createdAtUtc: string;
  stoppedAtUtc: string | null;
  stoppedByUserId: string | null;
  stopReason: string | null;
  /** Set on a tailor's own code. */
  tailorId: string | null;
  tailorUserId: string | null;
}

export interface CreateVoucherRequest {
  code: string;
  description: string;
  kind: VoucherKind;
  percentBps: number | null;
  amountMinor: number | null;
  maxDiscountMinor: number | null;
  minOrderMinor: number | null;
  startsAtUtc: string | null;
  expiresAtUtc: string | null;
  maxUses: number | null;
  maxUsesPerCustomer: number;
  listed: boolean;
  reason: string;
}

const post = (body: unknown): RequestInit => ({ method: 'POST', body: JSON.stringify(body) });

export function fetchVouchers(query: {
  code?: string;
  fromTailors?: boolean;
  page?: number;
  pageSize?: number;
}): Promise<PagedResponse<Voucher>> {
  const params = { ...query, fromTailors: query.fromTailors?.toString() };
  return apiRequest<PagedResponse<Voucher>>(`/api/admin/pricing/vouchers${queryString(params)}`);
}

export function createVoucher(request: CreateVoucherRequest): Promise<Voucher> {
  return apiRequest<Voucher>('/api/admin/pricing/vouchers', post(request));
}

export function stopVoucher(voucherId: string, reason: string): Promise<Voucher> {
  return apiRequest<Voucher>(`/api/admin/pricing/vouchers/${encodeURIComponent(voucherId)}/stop`, post({ reason }));
}
