import { apiRequest } from './client';

/** Limits from SavePremiumSettingsRequest in contracts/openapi.yaml. */
export const PREMIUM_PRICE_MIN_MINOR = 10_000;
export const PREMIUM_PRICE_MAX_MINOR = 100_000_000;
export const FREE_SCANS_MAX = 100;

export interface PremiumSettings {
  enabled: boolean;
  priceMinor: number;
  currency: string;
  freeScansPerMonth: number;
  providerPlanCode: string | null;
  updatedAtUtc: string;
  updatedByUserId: string | null;
}

export interface SavePremiumSettingsRequest {
  enabled: boolean;
  priceMinor: number;
  currency: 'NGN';
  freeScansPerMonth: number;
}

export function fetchPremiumSettings(): Promise<PremiumSettings> {
  return apiRequest<PremiumSettings>('/api/admin/premium/settings');
}

export function savePremiumSettings(request: SavePremiumSettingsRequest): Promise<PremiumSettings> {
  return apiRequest<PremiumSettings>('/api/admin/premium/settings', {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}

export interface ScanQuota {
  isPremium: boolean;
  freeScansPerMonth: number;
  extraScansThisMonth: number;
  usedThisMonth: number;
  remaining: number | null;
  resetsAtUtc: string;
}

export interface ScanQuotaGrant {
  id: string;
  userId: string;
  month: string;
  extraScans: number;
  reason: string;
  grantedByUserId: string;
  createdAtUtc: string;
}

export interface AdminScanQuota {
  userId: string;
  quota: ScanQuota;
  grants: ScanQuotaGrant[];
  monthlyLimitOverride?: number | null;
}

export function fetchUserScanQuota(userId: string): Promise<AdminScanQuota> {
  return apiRequest<AdminScanQuota>(`/api/admin/scan-quota/${encodeURIComponent(userId)}`);
}

export function grantUserScanQuota(
  userId: string,
  extraScans: number,
  reason: string
): Promise<AdminScanQuota> {
  return apiRequest<AdminScanQuota>(`/api/admin/scan-quota/${encodeURIComponent(userId)}/grants`, {
    method: 'POST',
    body: JSON.stringify({ extraScans, reason }),
  });
}

export function setUserMonthlyScanLimit(
  userId: string,
  monthlyScans: number | null,
  reason: string
): Promise<AdminScanQuota> {
  return apiRequest<AdminScanQuota>(`/api/admin/scan-quota/${encodeURIComponent(userId)}/monthly-limit`, {
    method: 'PUT',
    body: JSON.stringify({ monthlyScans, reason }),
  });
}
