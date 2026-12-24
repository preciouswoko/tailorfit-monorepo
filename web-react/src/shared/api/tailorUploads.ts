import { apiRequest, queryString, type PagedResponse } from './client';

export interface PhotoUploadSlot {
  photoId: string;
  uploadUrl: string;
}

/** The same limit as the mobile app. */
export const DESIGN_VIDEO_MAX_BYTES = 50 * 1024 * 1024;

export interface VideoUploadSlot {
  objectKey: string;
  uploadUrl: string;
}

export interface KycUploadSlot {
  documentId: string;
  type: string;
  uploadUrl: string;
}

export interface TailorDesignPhoto {
  photoId: string;
  url: string | null;
}

export interface TailorDesignItem {
  designId: string;
  tailorId: string;
  title: string;
  description: string | null;
  category: string;
  priceMinor: number;
  currency: string;
  turnaroundDays: number;
  isAvailable: boolean;
  status: 'Draft' | 'Published' | 'Archived';
  photos: TailorDesignPhoto[];
  completedOrders: number;
  averageRating: number | null;
  ratingCount: number;
  publishedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  videoUrl?: string | null;
}

export interface SaveTailorDesignRequest {
  title: string;
  description: string | null;
  category: string;
  priceMinor: number;
  turnaroundDays: number;
  isAvailable: boolean;
}

export const DESIGN_CATEGORIES = [
  'Agbada',
  'Kaftan',
  'Senator',
  'Suit',
  'Shirt',
  'Trousers',
  'Dress',
  'Gown',
  'SkirtAndBlouse',
  'Bridal',
  'Kids',
  'Other',
] as const;

export const KYC_DOCUMENT_TYPES = [
  'GovernmentId',
  'BusinessRegistration',
  'Portfolio',
] as const;

export function requestAdminTailorPhotoUpload(
  tailorId: string,
  contentType: string,
): Promise<PhotoUploadSlot> {
  return apiRequest<PhotoUploadSlot>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/photos`,
    { method: 'POST', body: JSON.stringify({ contentType }) },
  );
}

export function deleteAdminTailorPhoto(tailorId: string, photoId: string): Promise<void> {
  return apiRequest<void>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/photos/${encodeURIComponent(photoId)}`,
    { method: 'DELETE' },
  );
}

export function requestAdminTailorKycUpload(
  tailorId: string,
  type: string,
  contentType: string,
): Promise<KycUploadSlot> {
  return apiRequest<KycUploadSlot>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/kyc-documents`,
    { method: 'POST', body: JSON.stringify({ type, contentType }) },
  );
}

export function deleteAdminTailorKyc(tailorId: string, documentId: string): Promise<void> {
  return apiRequest<void>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/kyc-documents/${encodeURIComponent(documentId)}`,
    { method: 'DELETE' },
  );
}

export function fetchAdminTailorDesigns(
  tailorId: string,
  params: { status?: string; page?: number; pageSize?: number } = {},
): Promise<PagedResponse<TailorDesignItem>> {
  return apiRequest<PagedResponse<TailorDesignItem>>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs${queryString(params)}`,
    { cache: 'no-store' },
  );
}

export function createAdminTailorDesign(
  tailorId: string,
  request: SaveTailorDesignRequest,
): Promise<TailorDesignItem> {
  return apiRequest<TailorDesignItem>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs`,
    { method: 'POST', body: JSON.stringify(request) },
  );
}

export function requestAdminDesignPhotoUpload(
  tailorId: string,
  designId: string,
  contentType: string,
): Promise<PhotoUploadSlot> {
  return apiRequest<PhotoUploadSlot>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs/${encodeURIComponent(designId)}/photos`,
    { method: 'POST', body: JSON.stringify({ contentType }) },
  );
}

export function requestAdminDesignVideoUpload(
  tailorId: string,
  designId: string,
  contentType: string,
): Promise<VideoUploadSlot> {
  return apiRequest<VideoUploadSlot>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs/${encodeURIComponent(designId)}/video`,
    { method: 'POST', body: JSON.stringify({ contentType }) },
  );
}

export function deleteAdminDesignVideo(tailorId: string, designId: string): Promise<void> {
  return apiRequest<void>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs/${encodeURIComponent(designId)}/video`,
    { method: 'DELETE' },
  );
}

export function publishAdminTailorDesign(
  tailorId: string,
  designId: string,
): Promise<TailorDesignItem> {
  return apiRequest<TailorDesignItem>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/designs/${encodeURIComponent(designId)}/publish`,
    { method: 'POST' },
  );
}

/** Direct PUT of file bytes to a pre-signed R2 URL without sending any auth header. */
export async function uploadFileToPresignedUrl(
  uploadUrl: string,
  file: File,
  contentTypeOverride?: string,
): Promise<void> {
  const response = await fetch(uploadUrl, {
    method: 'PUT',
    headers: { 'Content-Type': contentTypeOverride || file.type },
    body: file,
  });
  if (!response.ok) {
    throw new Error(`File upload failed (${response.status}).`);
  }
}
