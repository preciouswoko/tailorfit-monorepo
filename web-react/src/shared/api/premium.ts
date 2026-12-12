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
