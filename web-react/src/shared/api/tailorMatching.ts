import { apiRequest } from './client';

/** Limits from SaveTailorMatchingSettingsRequest in contracts/openapi.yaml. */
export const WEIGHT_MIN = 0;
export const WEIGHT_MAX = 100;
export const START_RADIUS_MIN = 1;
export const START_RADIUS_MAX = 50;
export const MAX_RADIUS_MAX = 500;
export const MIN_RESULTS_MIN = 1;
export const MIN_RESULTS_MAX = 50;
export const MAX_LEAD_MIN = 7;
export const MAX_LEAD_MAX = 365;
export const MATCHING_REASON_MAX = 500;

export interface TailorMatchingSettings {
  distanceWeight: number;
  ratingWeight: number;
  priceWeight: number;
  leadTimeWeight: number;
  startRadiusKm: number;
  maxRadiusKm: number;
  minResults: number;
  maxLeadTimeDays: number;
  updatedAtUtc: string;
  updatedByUserId: string | null;
}

export interface SaveTailorMatchingSettingsRequest {
  distanceWeight: number;
  ratingWeight: number;
  priceWeight: number;
  leadTimeWeight: number;
  startRadiusKm: number;
  maxRadiusKm: number;
  minResults: number;
  maxLeadTimeDays: number;
  reason: string;
}

export function fetchTailorMatchingSettings(): Promise<TailorMatchingSettings> {
  return apiRequest<TailorMatchingSettings>('/api/admin/tailor-matching/settings');
}

export function saveTailorMatchingSettings(
  request: SaveTailorMatchingSettingsRequest,
): Promise<TailorMatchingSettings> {
  return apiRequest<TailorMatchingSettings>('/api/admin/tailor-matching/settings', {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}
