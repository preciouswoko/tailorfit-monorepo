import { apiRequest } from './client';

export type TailorDebtEntryKind = 'TailorCharged' | 'DebtRecovered' | 'DebtWaived' | (string & {});

export interface TailorDebtEntry {
  kind: TailorDebtEntryKind;
  orderId: string | null;
  amountMinor: number;
  description: string;
  atUtc: string;
}

export interface TailorDebt {
  tailorUserId: string;
  owedMinor: number;
  currency: string;
  entries: TailorDebtEntry[];
}

/** WaiveTailorDebtRequest.reason max length in contracts/openapi.yaml. */
export const WAIVE_DEBT_REASON_MAX = 300;

export function fetchAdminTailorDebt(tailorUserId: string): Promise<TailorDebt> {
  return apiRequest<TailorDebt>(`/api/admin/tailor-debts/${encodeURIComponent(tailorUserId)}`, {
    cache: 'no-store',
  });
}

export function waiveTailorDebt(
  tailorUserId: string,
  request: { amountMinor: number | null; reason: string },
): Promise<TailorDebt> {
  return apiRequest<TailorDebt>(`/api/admin/tailor-debts/${encodeURIComponent(tailorUserId)}/waive`, {
    method: 'POST',
    body: JSON.stringify({
      amountMinor: request.amountMinor,
      reason: request.reason.trim(),
    }),
  });
}
