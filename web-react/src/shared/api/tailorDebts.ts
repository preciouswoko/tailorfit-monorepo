import { apiRequest } from './client';

export type TailorDebtEntryKind = 'TailorCharged' | 'TripChargeReturned' | 'DebtRecovered' | 'DebtPaid' | 'DebtWaived' | (string & {});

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

export interface TailorDebtor {
  tailorUserId: string;
  fullName: string | null;
  owedMinor: number;
  lastMovementAtUtc: string;
  lastRemindedAtUtc: string | null;
}

/** RecordTailorDebtPaymentRequest.reference max length in contracts/openapi.yaml. */
export const DEBT_PAYMENT_REFERENCE_MAX = 80;

/** Every tailor who owes money, largest first. */
export function fetchTailorDebtors(): Promise<TailorDebtor[]> {
  return apiRequest<TailorDebtor[]>('/api/admin/tailor-debts', { cache: 'no-store' });
}

/** Records a bank transfer the tailor made. The API refuses a reference it already has. */
export function recordTailorDebtPayment(
  tailorUserId: string,
  request: { amountMinor: number; reference: string },
): Promise<TailorDebt> {
  return apiRequest<TailorDebt>(`/api/admin/tailor-debts/${encodeURIComponent(tailorUserId)}/payments`, {
    method: 'POST',
    body: JSON.stringify(request),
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
