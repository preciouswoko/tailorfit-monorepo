export interface AuthResponse {
  token: string;
  userId: string;
  email: string;
  role: string;
  refreshToken: string;
  accessTokenExpiresAtUtc: string;
}

export interface UserProfile {
  userId: string;
  email: string;
  fullName: string;
  role: string;
  phoneNumber: string | null;
  createdAtUtc: string;
  consents: { purpose: string; policyVersion: string; grantedAtUtc: string }[];
}

export interface AdminStats {
  usersByRole: {
    customer: number;
    tailor: number;
    rider: number;
    admin: number;
  };
  openTickets: number;
  pendingKyc: number;
}

/** One page of a list endpoint. */
export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export interface AdminUserSummary {
  userId: string;
  email: string;
  fullName: string;
  role: string;
  phoneNumber: string | null;
  createdAtUtc: string;
}

export interface AcceptedTerms {
  kind: string;
  version: string;
  acceptedAtUtc: string;
}

export interface AdminUserDetail extends AdminUserSummary {
  termsAccepted: AcceptedTerms[];
}

export interface TailorReviewSummary {
  tailorId: string;
  userId: string;
  businessName: string;
  city: string;
  countryCode: string;
  status: string;
  kycDocumentCount: number;
  submittedAtUtc: string | null;
}

export interface SocialHandles {
  instagram: string | null;
  tiktok: string | null;
  facebook: string | null;
  x: string | null;
  website: string | null;
}

export interface TailorAddress {
  line: string;
  city: string;
  region: string | null;
  countryCode: string;
  postalCode: string | null;
}

export interface TailorPhoto {
  photoId: string;
  url: string | null;
}

export interface KycDocument {
  documentId: string;
  type: string;
  contentType: string;
  uploadedAtUtc: string;
  downloadUrl: string | null;
}

/** The full profile an admin sees, including KYC document links. */
export interface TailorProfile {
  tailorId: string;
  userId: string;
  businessName: string;
  bio: string | null;
  address: TailorAddress;
  latitude: number;
  longitude: number;
  priceBand: string;
  leadTimeDays: number;
  socialHandles: SocialHandles;
  status: string;
  rejectionReason: string | null;
  photos: TailorPhoto[];
  kycDocuments: KycDocument[];
  missingKycDocuments: string[];
  submittedAtUtc: string | null;
  reviewedAtUtc: string | null;
}

export type AuditSubjectType = 'Tailor' | 'PricingRule' | 'LegalDocument' | 'Guarantor' | 'Blacklist' | 'User';

export interface AuditEntry {
  id: string;
  actorUserId: string;
  action: string;
  subjectType: AuditSubjectType;
  subjectId: string;
  details: string;
  createdAtUtc: string;
}

export interface AuthSession {
  accessToken: string;
  refreshToken: string;
}

export const REFRESH_TOKEN_KEY = 'tailorfit.admin.refreshToken';

const baseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

/** Shared with the realtime hook so the hub uses the same host as the API. */
export const apiBaseUrl = baseUrl;

/** The SignalR hub path, relative to the API base URL. */
export const realtimeHubUrl = `${baseUrl}/hubs/tailorfit`;

export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

interface AuthHooks {
  getAccessToken: () => string | null;
  getRefreshToken: () => string | null;
  onRefreshed: (session: AuthSession) => void;
  onExpired: () => void;
}

let hooks: AuthHooks | null = null;
let refreshInFlight: Promise<boolean> | null = null;

/** Wires the client to the in-memory session owned by the auth provider. */
export function configureApiAuth(next: AuthHooks): void {
  hooks = next;
}

async function errorMessage(response: Response): Promise<string> {
  try {
    const body = (await response.json()) as { error?: string };
    if (body?.error) return body.error;
  } catch {
    // Not JSON; fall through to the status text.
  }
  return response.statusText || `Request failed (${response.status})`;
}

async function send<T>(path: string, init: RequestInit, canRefresh: boolean): Promise<T> {
  const headers = new Headers(init.headers);
  const token = hooks?.getAccessToken() ?? null;
  if (token) headers.set('Authorization', `Bearer ${token}`);
  if (init.body != null && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json');

  const response = await fetch(`${baseUrl}${path}`, { ...init, headers });

  if (response.status === 401 && canRefresh) {
    const refreshed = await refreshAccessToken();
    if (refreshed) return send<T>(path, init, false);
  }

  if (!response.ok) throw new ApiError(response.status, await errorMessage(response));
  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

async function performRefresh(): Promise<boolean> {
  const token = hooks?.getRefreshToken();
  if (!token) {
    hooks?.onExpired();
    return false;
  }

  try {
    const response = await fetch(`${baseUrl}/api/auth/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: token }),
    });

    if (!response.ok) {
      hooks?.onExpired();
      return false;
    }

    const session = (await response.json()) as AuthResponse;
    hooks?.onRefreshed({ accessToken: session.token, refreshToken: session.refreshToken });
    return true;
  } catch {
    hooks?.onExpired();
    return false;
  }
}

/** Refreshes once for all callers that hit a 401 at the same time (refresh tokens are single-use). */
export function refreshAccessToken(): Promise<boolean> {
  refreshInFlight ??= performRefresh().finally(() => {
    refreshInFlight = null;
  });
  return refreshInFlight;
}

export function loginRequest(email: string, password: string): Promise<AuthResponse> {
  return send<AuthResponse>(
    '/api/auth/login',
    { method: 'POST', body: JSON.stringify({ email, password }) },
    false
  );
}

export function fetchMe(): Promise<UserProfile> {
  return send<UserProfile>('/api/users/me', {}, true);
}

export function fetchAdminStats(): Promise<AdminStats> {
  return send<AdminStats>('/api/admin/stats', {}, true);
}

function queryString(params: Record<string, string | number | undefined | null>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') search.set(key, String(value));
  }
  const text = search.toString();
  return text ? `?${text}` : '';
}

export interface UserDirectoryQuery {
  role?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export function fetchAdminUsers(query: UserDirectoryQuery): Promise<PagedResponse<AdminUserSummary>> {
  return send<PagedResponse<AdminUserSummary>>(
    `/api/admin/users${queryString({
      role: query.role,
      search: query.search,
      page: query.page,
      pageSize: query.pageSize,
    })}`,
    {},
    true
  );
}

export function fetchAdminUser(userId: string): Promise<AdminUserDetail> {
  return send<AdminUserDetail>(`/api/admin/users/${encodeURIComponent(userId)}`, {}, true);
}

export interface KycQueueQuery {
  status?: string;
  page?: number;
  pageSize?: number;
}

export function fetchKycQueue(query: KycQueueQuery): Promise<PagedResponse<TailorReviewSummary>> {
  return send<PagedResponse<TailorReviewSummary>>(
    `/api/admin/tailors${queryString({ status: query.status, page: query.page, pageSize: query.pageSize })}`,
    {},
    true
  );
}

/** Always fetched when a review panel opens: document and photo links are short-lived and never cached. */
export function fetchTailorForReview(tailorId: string): Promise<TailorProfile> {
  return send<TailorProfile>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}`,
    { cache: 'no-store' },
    true
  );
}

export function verifyTailor(tailorId: string): Promise<TailorProfile> {
  return send<TailorProfile>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/verify`,
    { method: 'POST' },
    true
  );
}

export function rejectTailor(tailorId: string, reason: string): Promise<TailorProfile> {
  return send<TailorProfile>(
    `/api/admin/tailors/${encodeURIComponent(tailorId)}/reject`,
    { method: 'POST', body: JSON.stringify({ reason }) },
    true
  );
}

export interface AuditQuery {
  action?: string;
  subjectType?: string;
  subjectId?: string;
  actorUserId?: string;
  page?: number;
  pageSize?: number;
}

export function fetchAuditEntries(query: AuditQuery): Promise<PagedResponse<AuditEntry>> {
  return send<PagedResponse<AuditEntry>>(
    `/api/admin/audit${queryString({
      action: query.action,
      subjectType: query.subjectType,
      subjectId: query.subjectId,
      actorUserId: query.actorUserId,
      page: query.page,
      pageSize: query.pageSize,
    })}`,
    {},
    true
  );
}

/** Revokes the refresh-token family. Uses the auth client so an expired access token is refreshed first. */
export function logoutRequest(refreshToken: string): Promise<void> {
  return send<void>(
    '/api/auth/logout',
    { method: 'POST', body: JSON.stringify({ refreshToken }) },
    true
  );
}
