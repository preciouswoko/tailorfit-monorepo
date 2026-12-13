import { apiRequest } from './client';

export type PopupAudience = 'All' | 'Customer' | 'Tailor' | 'Rider' | 'SpecificUsers';

export interface ContentUploadUrlResponse {
  objectKey: string;
  uploadUrl: string;
}

export interface OnboardingSlideItem {
  slideId: string;
  imageUrl: string | null;
  imageObjectKey: string | null;
  badge: string | null;
  title: string | null;
  description: string | null;
  sortOrder: number;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface SaveOnboardingSlideRequest {
  imageObjectKey: string;
  badge?: string | null;
  title?: string | null;
  description?: string | null;
  sortOrder: number;
  isActive: boolean;
}

export interface PopupCampaignItem {
  popupId: string;
  name: string;
  imageUrl: string | null;
  imageObjectKey: string | null;
  targetAudience: PopupAudience;
  targetUserIds: string[];
  title: string | null;
  body: string | null;
  ctaLabel: string | null;
  ctaRoute: string | null;
  startsAtUtc: string | null;
  endsAtUtc: string | null;
  isActive: boolean;
  dismissalCount: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface SavePopupCampaignRequest {
  name: string;
  imageObjectKey: string;
  targetAudience: PopupAudience;
  targetUserIds?: string[];
  title?: string | null;
  body?: string | null;
  ctaLabel?: string | null;
  ctaRoute?: string | null;
  startsAtUtc?: string | null;
  endsAtUtc?: string | null;
  isActive: boolean;
}

export function fetchOnboardingSlides(): Promise<OnboardingSlideItem[]> {
  return apiRequest<OnboardingSlideItem[]>('/api/admin/content/onboarding');
}

export function requestOnboardingUploadUrl(contentType: string): Promise<ContentUploadUrlResponse> {
  return apiRequest<ContentUploadUrlResponse>('/api/admin/content/onboarding/upload-url', {
    method: 'POST',
    body: JSON.stringify({ contentType }),
  });
}

export function createOnboardingSlide(request: SaveOnboardingSlideRequest): Promise<OnboardingSlideItem> {
  return apiRequest<OnboardingSlideItem>('/api/admin/content/onboarding', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

export function updateOnboardingSlide(
  slideId: string,
  request: SaveOnboardingSlideRequest,
): Promise<OnboardingSlideItem> {
  return apiRequest<OnboardingSlideItem>(`/api/admin/content/onboarding/${encodeURIComponent(slideId)}`, {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}

export function deleteOnboardingSlide(slideId: string): Promise<void> {
  return apiRequest<void>(`/api/admin/content/onboarding/${encodeURIComponent(slideId)}`, {
    method: 'DELETE',
  });
}

export function fetchPopupCampaigns(): Promise<PopupCampaignItem[]> {
  return apiRequest<PopupCampaignItem[]>('/api/admin/content/popups');
}

export function requestPopupUploadUrl(contentType: string): Promise<ContentUploadUrlResponse> {
  return apiRequest<ContentUploadUrlResponse>('/api/admin/content/popups/upload-url', {
    method: 'POST',
    body: JSON.stringify({ contentType }),
  });
}

export function createPopupCampaign(request: SavePopupCampaignRequest): Promise<PopupCampaignItem> {
  return apiRequest<PopupCampaignItem>('/api/admin/content/popups', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

export function updatePopupCampaign(
  popupId: string,
  request: SavePopupCampaignRequest,
): Promise<PopupCampaignItem> {
  return apiRequest<PopupCampaignItem>(`/api/admin/content/popups/${encodeURIComponent(popupId)}`, {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}

export function deletePopupCampaign(popupId: string): Promise<void> {
  return apiRequest<void>(`/api/admin/content/popups/${encodeURIComponent(popupId)}`, {
    method: 'DELETE',
  });
}

/** Direct PUT of image bytes to a pre-signed R2 URL without sending any auth header. */
export async function uploadImageToPresignedUrl(uploadUrl: string, file: File): Promise<void> {
  const response = await fetch(uploadUrl, {
    method: 'PUT',
    headers: { 'Content-Type': file.type },
    body: file,
  });
  if (!response.ok) {
    throw new Error(`Image upload failed (${response.status}).`);
  }
}
