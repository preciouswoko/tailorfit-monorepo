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

export interface AuthSession {
  accessToken: string;
  refreshToken: string;
}

export const REFRESH_TOKEN_KEY = 'tailorfit.admin.refreshToken';

const baseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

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

/** Revokes the refresh-token family. Uses the auth client so an expired access token is refreshed first. */
export function logoutRequest(refreshToken: string): Promise<void> {
  return send<void>(
    '/api/auth/logout',
    { method: 'POST', body: JSON.stringify({ refreshToken }) },
    true
  );
}
