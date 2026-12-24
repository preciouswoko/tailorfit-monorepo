export interface AuthResponse {
  token: string;
  userId: string;
  email: string;
  role: string;
  refreshToken: string;
  accessTokenExpiresAtUtc: string;
}

export type Gender = 'Male' | 'Female';

export interface UserProfile {
  userId: string;
  email: string;
  fullName: string;
  role: string;
  phoneNumber: string | null;
  gender?: Gender | null;
  jobTitle?: string | null;
  department?: string | null;
  adminPermissions?: string[];
  mustChangePassword?: boolean;
  profilePhotoUrl?: string | null;
  profileUpdateCount?: number;
  lastProfileUpdatedAtUtc?: string | null;
  createdAtUtc: string;
  consents: { purpose: string; policyVersion: string; grantedAtUtc: string }[];
}

export interface ProfilePhotoUploadResponse {
  objectKey: string;
  uploadUrl: string;
  photoUrl?: string | null;
  expiresInSeconds: number;
}

export interface UpdateMyProfileRequest {
  fullName?: string | null;
  phoneNumber?: string | null;
  jobTitle?: string | null;
  department?: string | null;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface AdminPermissionInfo {
  key: string;
  label: string;
  description: string;
}

export interface AdminStaffMember {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber: string | null;
  jobTitle: string | null;
  department: string | null;
  permissions: string[];
  isSuperAdmin: boolean;
  isSuspended: boolean;
  suspendedAtUtc: string | null;
  mustChangePassword: boolean;
  lastActiveAtUtc: string | null;
  createdAtUtc: string;
}

export interface AdminStaffListResponse {
  items: AdminStaffMember[];
  availablePermissions: AdminPermissionInfo[];
}

export interface CreateAdminStaffRequest {
  email: string;
  fullName: string;
  phoneNumber?: string | null;
  jobTitle?: string | null;
  department?: string | null;
  temporaryPassword: string;
  permissions: string[];
}

export interface UpdateAdminStaffRequest {
  fullName?: string | null;
  phoneNumber?: string | null;
  jobTitle?: string | null;
  department?: string | null;
  permissions?: string[] | null;
}

export interface ResetAdminStaffPasswordRequest {
  temporaryPassword: string;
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

export interface AdminReviewPhoto {
  photoId: string;
  url: string | null;
  uploadedAtUtc: string;
}

export interface AdminReview {
  reviewId: string;
  orderId: string;
  orderTitle: string;
  designId: string | null;
  tailorId: string;
  customerUserId: string;
  customerName: string;
  customerEmail: string | null;
  rating: number;
  condition: 'Excellent' | 'Good' | 'Fair' | 'Poor' | string;
  comment: string | null;
  status: 'Published' | 'Hidden' | string;
  adminModerationNote: string | null;
  moderatedByUserId: string | null;
  moderatedAtUtc: string | null;
  photos: AdminReviewPhoto[];
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface AdminProfileChange {
  id: string;
  fieldName: string;
  oldValue: string | null;
  newValue: string | null;
  changedByUserId: string;
  changedAtUtc: string;
}

export interface AdminUserSummary {
  userId: string;
  email: string;
  fullName: string;
  role: string;
  phoneNumber: string | null;
  gender?: Gender | null;
  profilePhotoUrl?: string | null;
  profileUpdateCount?: number;
  lastProfileUpdatedAtUtc?: string | null;
  createdAtUtc: string;
}

export interface AcceptedTerms {
  kind: string;
  version: string;
  acceptedAtUtc: string;
}

export interface AdminUserDetail extends AdminUserSummary {
  termsAccepted: AcceptedTerms[];
  profileChanges?: AdminProfileChange[];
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
  tikTok: string | null;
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

export interface RiderReviewSummary {
  riderId: string;
  userId: string;
  vehicleType: string;
  plateNumber: string;
  city: string;
  countryCode: string;
  status: string;
  documentCount: number;
  submittedAtUtc: string | null;
}

export interface RiderDocument {
  documentId: string;
  type: string;
  contentType: string;
  uploadedAtUtc: string;
  downloadUrl: string | null;
}

/** The full rider profile an admin sees, including licence and vehicle photo links. */
export interface RiderProfile {
  riderId: string;
  userId: string;
  vehicleType: string;
  plateNumber: string;
  licenceNumber: string;
  licenceExpiry: string;
  city: string;
  countryCode: string;
  status: string;
  rejectionReason: string | null;
  isOnline: boolean;
  onlineSinceUtc: string | null;
  lastLocationPingAtUtc: string | null;
  documents: RiderDocument[];
  missingDocuments: string[];
  submittedAtUtc: string | null;
  reviewedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export type AuditSubjectType = 'Tailor' | 'TailorMatchingSettings' | 'Rider' | 'PricingRule' | 'TaxRule' | 'DeliveryTariff' | 'FreeTripGrant' | 'LegalDocument' | 'Guarantor' | 'Blacklist' | 'DeliveryTrip' | 'User' | 'Payout' | 'Refund' | 'FabricInvoice' | 'Order' | 'SupportTicket' | 'MeasurementReminder' | 'PremiumSettings' | 'PremiumSubscription' | 'ScanQuota' | 'OnboardingSlide' | 'PopupCampaign' | 'CustomerKyc' | 'KycConfirmation';

export interface AuditEntry {
  id: string;
  actorUserId: string;
  actorEmail?: string | null;
  action: string;
  subjectType: AuditSubjectType;
  subjectId: string;
  subjectEmail?: string | null;
  details: string;
  createdAtUtc: string;
}

export interface AuthSession {
  accessToken: string;
  refreshToken: string;
}

export const REFRESH_TOKEN_KEY = 'tailorfit.admin.refreshToken';

const DEVICE_ID_KEY = 'tailorfit.admin.deviceId';

/**
 * A random id for this browser, sent on every call. The API counts wrong passwords per known device, so someone else
 * guessing an admin's password can't lock the admin out of the browser they already use.
 */
function deviceId(): string {
  let id = localStorage.getItem(DEVICE_ID_KEY);
  if (!id) {
    id = Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('');
    localStorage.setItem(DEVICE_ID_KEY, id);
  }
  return id;
}

const DEVICE_ID_HEADER = 'X-TailorFit-Device-Id';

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
  headers.set(DEVICE_ID_HEADER, deviceId());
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
      headers: { 'Content-Type': 'application/json', [DEVICE_ID_HEADER]: deviceId() },
      body: JSON.stringify({ refreshToken: token }),
    });

    if (!response.ok) {
      if (response.status === 401 || response.status === 403) hooks?.onExpired();
      return false;
    }

    const session = (await response.json()) as AuthResponse;
    hooks?.onRefreshed({ accessToken: session.token, refreshToken: session.refreshToken });
    return true;
  } catch {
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

export async function loginRequest(email: string, password: string): Promise<AuthResponse> {
  const response = await fetch(`${baseUrl}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', [DEVICE_ID_HEADER]: deviceId() },
    body: JSON.stringify({ email, password }),
  });

  if (response.status === 202) {
    throw new ApiError(403, 'This portal is for TailorFit administrators.');
  }
  if (!response.ok) throw new ApiError(response.status, await errorMessage(response));
  const session = (await response.json()) as AuthResponse;
  if (!session.token || !session.refreshToken) {
    throw new ApiError(401, 'Unexpected sign-in response.');
  }
  return session;
}

/** An authenticated call that refreshes the session once on a 401. For feature API modules. */
export function apiRequest<T>(path: string, init: RequestInit = {}): Promise<T> {
  return send<T>(path, init, true);
}

export function fetchMe(): Promise<UserProfile> {
  return send<UserProfile>('/api/users/me', {}, true);
}

export function fetchAdminStats(): Promise<AdminStats> {
  return send<AdminStats>('/api/admin/stats', {}, true);
}

export function queryString(params: Record<string, string | number | undefined | null>): string {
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

export function fetchRiderKycQueue(query: KycQueueQuery): Promise<PagedResponse<RiderReviewSummary>> {
  return send<PagedResponse<RiderReviewSummary>>(
    `/api/admin/riders${queryString({ status: query.status, page: query.page, pageSize: query.pageSize })}`,
    {},
    true
  );
}

/** Always fetched when a review panel opens: licence and vehicle links are short-lived and never cached. */
export function fetchRiderForReview(riderId: string): Promise<RiderProfile> {
  return send<RiderProfile>(
    `/api/admin/riders/${encodeURIComponent(riderId)}`,
    { cache: 'no-store' },
    true
  );
}

export function verifyRider(riderId: string): Promise<RiderProfile> {
  return send<RiderProfile>(
    `/api/admin/riders/${encodeURIComponent(riderId)}/verify`,
    { method: 'POST' },
    true
  );
}

export function rejectRider(riderId: string, reason: string): Promise<RiderProfile> {
  return send<RiderProfile>(
    `/api/admin/riders/${encodeURIComponent(riderId)}/reject`,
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

export type GuarantorStatus = 'Pending' | 'Verified' | 'Rejected';

export interface Guarantor {
  id: string;
  fullName: string;
  phoneNumber: string;
  email: string | null;
  address: string;
  occupation: string;
  relationship: string;
  idType: string;
  idNumber: string;
  status: GuarantorStatus;
  rejectionReason: string | null;
  createdAtUtc: string;
  decidedAtUtc: string | null;
}

export interface GuarantorInvestigation {
  contactChecked: boolean;
  idChecked: boolean;
  addressChecked: boolean;
  notes: string | null;
  decidedBy: string | null;
}

export interface AdminGuarantor extends Guarantor {
  userId: string;
  userEmail: string;
  userRole: string;
  investigation: GuarantorInvestigation;
}

export interface NextOfKin {
  fullName: string;
  relationship: string;
  phoneNumber: string;
  address: string;
}

export type DueDiligenceLevel = 'None' | 'Basic' | 'Verified';

export interface DueDiligenceStatus {
  userId: string;
  role: string;
  level: DueDiligenceLevel;
  missing: string[];
  nextOfKin: NextOfKin | null;
  guarantors: Guarantor[];
  guarantorsRequired: number;
  canRiderGoOnline: boolean;
}

export interface GuarantorQueueQuery {
  status?: string;
  page?: number;
  pageSize?: number;
}

export function fetchGuarantorQueue(query: GuarantorQueueQuery): Promise<PagedResponse<AdminGuarantor>> {
  return send<PagedResponse<AdminGuarantor>>(
    `/api/admin/compliance/guarantors${queryString({
      status: query.status,
      page: query.page,
      pageSize: query.pageSize,
    })}`,
    {},
    true
  );
}

export function fetchUserDueDiligence(userId: string): Promise<DueDiligenceStatus> {
  return send<DueDiligenceStatus>(`/api/admin/compliance/users/${encodeURIComponent(userId)}`, {}, true);
}

export interface VerifyGuarantorRequest {
  contactChecked: boolean;
  idChecked: boolean;
  addressChecked: boolean;
  notes: string | null;
}

export function verifyGuarantor(id: string, request: VerifyGuarantorRequest): Promise<AdminGuarantor> {
  return send<AdminGuarantor>(
    `/api/admin/compliance/guarantors/${encodeURIComponent(id)}/verify`,
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export interface RejectGuarantorRequest {
  reason: string;
  notes: string | null;
}

export function rejectGuarantor(id: string, request: RejectGuarantorRequest): Promise<AdminGuarantor> {
  return send<AdminGuarantor>(
    `/api/admin/compliance/guarantors/${encodeURIComponent(id)}/reject`,
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export type BlacklistKind = 'Email' | 'Phone' | 'IdNumber' | 'Device' | 'BankAccount';

export interface BlacklistEntry {
  id: string;
  kind: BlacklistKind;
  value: string;
  reason: string;
  evidence: string | null;
  createdBy: string;
  createdAtUtc: string;
  removedBy: string | null;
  removedAtUtc: string | null;
  removalReason: string | null;
}

export interface BlacklistQuery {
  kind?: string;
  search?: string;
  includeRemoved?: boolean;
  page?: number;
  pageSize?: number;
}

export function fetchBlacklist(query: BlacklistQuery): Promise<PagedResponse<BlacklistEntry>> {
  return send<PagedResponse<BlacklistEntry>>(
    `/api/admin/compliance/blacklist${queryString({
      kind: query.kind,
      search: query.search,
      includeRemoved: query.includeRemoved ? 'true' : undefined,
      page: query.page,
      pageSize: query.pageSize,
    })}`,
    {},
    true
  );
}

export interface CreateBlacklistEntryRequest {
  kind: BlacklistKind;
  value: string;
  reason: string;
  evidence: string | null;
}

export function addBlacklistEntry(request: CreateBlacklistEntryRequest): Promise<BlacklistEntry> {
  return send<BlacklistEntry>(
    '/api/admin/compliance/blacklist',
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export interface RemoveBlacklistEntryRequest {
  reason: string;
}

export function removeBlacklistEntry(
  entryId: string,
  request: RemoveBlacklistEntryRequest
): Promise<BlacklistEntry> {
  return send<BlacklistEntry>(
    `/api/admin/compliance/blacklist/${encodeURIComponent(entryId)}/remove`,
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export type SecurityEventType =
  | 'SignUp'
  | 'SignIn'
  | 'SignInFailed'
  | 'SignInChallenged'
  | 'NewDevice'
  | 'NewCountry'
  | 'RepeatedFailedSignIns'
  | 'DeviceRemoved'
  | 'SignedOutEverywhere'
  | 'DormantAlert'
  | 'KycSubmitted'
  | 'PayoutAccountChanged'
  | 'DeletionRequested'
  | 'DeletionCancelled';

export interface KnownDevice {
  id: string;
  label: string;
  firstSeenAtUtc: string;
  lastSeenAtUtc: string;
  lastIpAddress: string | null;
  lastCountry: string | null;
}

export interface SecurityEvent {
  id: string;
  userId: string;
  type: SecurityEventType;
  createdAtUtc: string;
  ipAddress: string | null;
  country: string | null;
  latitude: number | null;
  longitude: number | null;
  deviceLabel: string | null;
  detail: string | null;
}

export interface UserSecurityOverview {
  userId: string;
  lastActiveAtUtc: string | null;
  isDormant: boolean;
  devices: KnownDevice[];
  recentEvents: SecurityEvent[];
}

export interface SecurityEventQuery {
  type?: string;
  userId?: string;
  page?: number;
  pageSize?: number;
}

export function fetchUserSecurity(userId: string): Promise<UserSecurityOverview> {
  return send<UserSecurityOverview>(`/api/admin/security/users/${encodeURIComponent(userId)}`, {}, true);
}

export function fetchSecurityEvents(query: SecurityEventQuery): Promise<PagedResponse<SecurityEvent>> {
  return send<PagedResponse<SecurityEvent>>(
    `/api/admin/security/events${queryString({
      type: query.type,
      userId: query.userId,
      page: query.page,
      pageSize: query.pageSize,
    })}`,
    {},
    true
  );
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

export function updateMyProfile(request: UpdateMyProfileRequest): Promise<UserProfile> {
  return send<UserProfile>(
    '/api/users/me',
    { method: 'PATCH', body: JSON.stringify(request) },
    true
  );
}

export function requestMyProfilePhotoUpload(contentType: string): Promise<ProfilePhotoUploadResponse> {
  return send<ProfilePhotoUploadResponse>(
    '/api/users/me/photo',
    { method: 'POST', body: JSON.stringify({ contentType }) },
    true
  );
}

export function removeMyProfilePhoto(): Promise<UserProfile> {
  return send<UserProfile>('/api/users/me/photo', { method: 'DELETE' }, true);
}

export function fetchAdminReviews(query: {
  status?: string;
  condition?: string;
  maxRating?: number;
  search?: string;
  page?: number;
  pageSize?: number;
}): Promise<PagedResponse<AdminReview>> {
  const params = new URLSearchParams();
  if (query.status && query.status !== 'All') params.set('status', query.status);
  if (query.condition && query.condition !== 'All') params.set('condition', query.condition);
  if (query.maxRating) params.set('maxRating', String(query.maxRating));
  if (query.search?.trim()) params.set('search', query.search.trim());
  if (query.page) params.set('page', String(query.page));
  if (query.pageSize) params.set('pageSize', String(query.pageSize));
  const qs = params.toString();
  return send<PagedResponse<AdminReview>>(`/api/admin/reviews${qs ? `?${qs}` : ''}`, {}, true);
}

export function moderateAdminReview(
  reviewId: string,
  request: { status: 'Published' | 'Hidden'; moderationNote?: string | null }
): Promise<AdminReview> {
  return send<AdminReview>(
    `/api/admin/reviews/${encodeURIComponent(reviewId)}/moderate`,
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export function deleteAdminReview(reviewId: string): Promise<void> {
  return send<void>(`/api/admin/reviews/${encodeURIComponent(reviewId)}`, { method: 'DELETE' }, true);
}

export async function uploadPresignedFile(uploadUrl: string, file: File): Promise<void> {
  const response = await fetch(uploadUrl, {
    method: 'PUT',
    headers: { 'Content-Type': file.type },
    body: file,
  });
  if (!response.ok) {
    throw new Error(`Photo upload failed (HTTP ${response.status}).`);
  }
}

export function changeMyPassword(request: ChangePasswordRequest): Promise<AuthResponse> {
  return send<AuthResponse>(
    '/api/users/me/password',
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export function fetchAdminStaff(): Promise<AdminStaffListResponse> {
  return send<AdminStaffListResponse>('/api/admin/staff', {}, true);
}

export function createAdminStaff(request: CreateAdminStaffRequest): Promise<AdminStaffMember> {
  return send<AdminStaffMember>(
    '/api/admin/staff',
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}

export function updateAdminStaff(
  userId: string,
  request: UpdateAdminStaffRequest
): Promise<AdminStaffMember> {
  return send<AdminStaffMember>(
    `/api/admin/staff/${encodeURIComponent(userId)}`,
    { method: 'PATCH', body: JSON.stringify(request) },
    true
  );
}

export function suspendAdminStaff(userId: string): Promise<AdminStaffMember> {
  return send<AdminStaffMember>(
    `/api/admin/staff/${encodeURIComponent(userId)}/suspend`,
    { method: 'POST' },
    true
  );
}

export function reactivateAdminStaff(userId: string): Promise<AdminStaffMember> {
  return send<AdminStaffMember>(
    `/api/admin/staff/${encodeURIComponent(userId)}/reactivate`,
    { method: 'POST' },
    true
  );
}

export function resetAdminStaffPassword(
  userId: string,
  request: ResetAdminStaffPasswordRequest
): Promise<AdminStaffMember> {
  return send<AdminStaffMember>(
    `/api/admin/staff/${encodeURIComponent(userId)}/reset-password`,
    { method: 'POST', body: JSON.stringify(request) },
    true
  );
}
