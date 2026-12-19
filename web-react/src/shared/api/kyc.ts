import { apiRequest, queryString, type PagedResponse } from './client';

export type CustomerKycStatus = 'Draft' | 'Pending' | 'Verified' | 'Rejected';

export type KycConfirmationSubjectType = 'Customer' | 'Tailor' | 'Rider' | 'Guarantor';

export interface CustomerKycDocument {
  documentId: string;
  type: 'IdDocument' | 'Selfie' | string;
  contentType: string;
  uploadedAtUtc: string;
  downloadUrl: string | null;
}

export interface AdminCustomerKycSummary {
  kycId: string;
  userId: string;
  userEmail: string;
  userPhone: string | null;
  idType: string;
  status: CustomerKycStatus;
  documentCount: number;
  submittedAtUtc: string | null;
  reviewedAtUtc: string | null;
}

export interface AdminCustomerKyc {
  kycId: string;
  userId: string;
  idType: string;
  idNumber: string;
  status: CustomerKycStatus;
  rejectionReason: string | null;
  documents: CustomerKycDocument[];
  missingDocuments: string[];
  submittedAtUtc: string | null;
  reviewedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  userEmail: string;
  userPhone: string | null;
  reviewNotes: string | null;
  reviewedBy: string | null;
}

export interface KycConfirmationAttachment {
  attachmentId: string;
  subjectType: KycConfirmationSubjectType;
  subjectId: string;
  fileName: string;
  contentType: string;
  note: string | null;
  uploadedBy: string;
  uploadedAtUtc: string;
  downloadUrl: string | null;
}

export interface KycConfirmationUploadSlot {
  attachmentId: string;
  uploadUrl: string;
  expiresAtUtc: string;
}

export function fetchCustomerKycQueue(params: {
  status?: string;
  page?: number;
  pageSize?: number;
}): Promise<PagedResponse<AdminCustomerKycSummary>> {
  return apiRequest<PagedResponse<AdminCustomerKycSummary>>(
    `/api/admin/compliance/customer-kyc${queryString(params)}`,
    { cache: 'no-store' },
  );
}

export function fetchCustomerKycForReview(kycId: string): Promise<AdminCustomerKyc> {
  return apiRequest<AdminCustomerKyc>(
    `/api/admin/compliance/customer-kyc/${encodeURIComponent(kycId)}`,
    { cache: 'no-store' },
  );
}

export function verifyCustomerKyc(kycId: string, notes?: string | null): Promise<AdminCustomerKyc> {
  return apiRequest<AdminCustomerKyc>(
    `/api/admin/compliance/customer-kyc/${encodeURIComponent(kycId)}/verify`,
    { method: 'POST', body: JSON.stringify({ notes: notes || null }) },
  );
}

export function rejectCustomerKyc(
  kycId: string,
  reason: string,
  notes?: string | null,
): Promise<AdminCustomerKyc> {
  return apiRequest<AdminCustomerKyc>(
    `/api/admin/compliance/customer-kyc/${encodeURIComponent(kycId)}/reject`,
    { method: 'POST', body: JSON.stringify({ reason, notes: notes || null }) },
  );
}

export function fetchKycConfirmations(
  subjectType: KycConfirmationSubjectType,
  subjectId: string,
): Promise<KycConfirmationAttachment[]> {
  return apiRequest<KycConfirmationAttachment[]>(
    `/api/admin/compliance/kyc-confirmations${queryString({ subjectType, subjectId })}`,
    { cache: 'no-store' },
  );
}

export function requestKycConfirmationUpload(payload: {
  subjectType: KycConfirmationSubjectType;
  subjectId: string;
  contentType: string;
  fileName: string;
  note?: string | null;
}): Promise<KycConfirmationUploadSlot> {
  return apiRequest<KycConfirmationUploadSlot>('/api/admin/compliance/kyc-confirmations', {
    method: 'POST',
    body: JSON.stringify({
      subjectType: payload.subjectType,
      subjectId: payload.subjectId,
      contentType: payload.contentType,
      fileName: payload.fileName,
      note: payload.note?.trim() || null,
    }),
  });
}

export function deleteKycConfirmation(attachmentId: string): Promise<void> {
  return apiRequest<void>(
    `/api/admin/compliance/kyc-confirmations/${encodeURIComponent(attachmentId)}`,
    { method: 'DELETE' },
  );
}
