import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import {
  configureApiAuth,
  fetchMe,
  loginRequest,
  logoutRequest,
  refreshAccessToken,
  REFRESH_TOKEN_KEY,
  type AuthResponse,
  type AuthSession,
  type UserProfile,
} from '../../shared/api/client';

type AuthStatus = 'restoring' | 'signedOut' | 'signedIn';

interface AuthContextValue {
  status: AuthStatus;
  user: UserProfile | null;
  accessToken: string | null;
  /** Reads the live access token; safe to hand to long-lived transports such as SignalR. */
  getAccessToken: () => string | null;
  notice: string | null;
  isSuperAdmin: boolean;
  hasPermission: (permission: string) => boolean;
  updateUserProfile: (profile: UserProfile) => void;
  applyFreshAuth: (auth: AuthResponse) => Promise<void>;
  signIn: (email: string, password: string) => Promise<boolean>;
  signOut: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const accessRef = useRef<string | null>(null);
  const refreshRef = useRef<string | null>(sessionStorage.getItem(REFRESH_TOKEN_KEY));
  const restoreStarted = useRef(false);

  const [status, setStatus] = useState<AuthStatus>('restoring');
  const [user, setUser] = useState<UserProfile | null>(null);
  const [accessToken, setAccessToken] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const applySession = useCallback((session: AuthSession) => {
    accessRef.current = session.accessToken;
    refreshRef.current = session.refreshToken;
    sessionStorage.setItem(REFRESH_TOKEN_KEY, session.refreshToken);
    setAccessToken(session.accessToken);
  }, []);

  const clearSession = useCallback(() => {
    accessRef.current = null;
    refreshRef.current = null;
    sessionStorage.removeItem(REFRESH_TOKEN_KEY);
    setAccessToken(null);
  }, []);

  const readAccessToken = useCallback(() => accessRef.current, []);

  const expire = useCallback(() => {
    clearSession();
    setUser(null);
    setStatus('signedOut');
    setNotice('Your session expired. Sign in again.');
  }, [clearSession]);

  const restore = useCallback(async () => {
    if (!refreshRef.current) {
      setStatus('signedOut');
      return;
    }

    const refreshed = await refreshAccessToken();
    if (!refreshed) return; // onExpired already moved the provider to signedOut.

    try {
      const me = await fetchMe();
      if (me.role !== 'Admin') {
        await rejectNonAdmin();
        return;
      }

      setUser(me);
      setStatus('signedIn');
    } catch {
      clearSession();
      setUser(null);
      setStatus('signedOut');
    }

    async function rejectNonAdmin() {
      const refreshToken = refreshRef.current;
      if (refreshToken) await logoutRequest(refreshToken).catch(() => undefined);
      clearSession();
      setUser(null);
      setStatus('signedOut');
      setNotice('This portal is for TailorFit administrators.');
    }
  }, [clearSession]);

  useEffect(() => {
    configureApiAuth({
      getAccessToken: () => accessRef.current,
      getRefreshToken: () => refreshRef.current,
      onRefreshed: applySession,
      onExpired: expire,
    });

    // React StrictMode runs this effect twice in development; the restore must happen once.
    if (restoreStarted.current) return;
    restoreStarted.current = true;
    void restore();
  }, [applySession, expire, restore]);

  const signIn = useCallback(
    async (email: string, password: string) => {
      setNotice(null);
      const session = await loginRequest(email, password);
      if (session.role !== 'Admin') {
        await logoutRequest(session.refreshToken).catch(() => undefined);
        clearSession();
        setUser(null);
        setStatus('signedOut');
        setNotice('This portal is for TailorFit administrators.');
        return false;
      }

      applySession({ accessToken: session.token, refreshToken: session.refreshToken });

      try {
        const me = await fetchMe();
        if (me.role !== 'Admin') {
          const refreshToken = refreshRef.current;
          if (refreshToken) await logoutRequest(refreshToken).catch(() => undefined);
          clearSession();
          setUser(null);
          setStatus('signedOut');
          setNotice('This portal is for TailorFit administrators.');
          return false;
        }

        setUser(me);
        setStatus('signedIn');
        return true;
      } catch (error) {
        const refreshToken = refreshRef.current;
        if (refreshToken) await logoutRequest(refreshToken).catch(() => undefined);
        clearSession();
        setUser(null);
        setStatus('signedOut');
        throw error;
      }
    },
    [applySession, clearSession]
  );

  const signOut = useCallback(async () => {
    const refreshToken = refreshRef.current;
    if (refreshToken) await logoutRequest(refreshToken).catch(() => undefined);

    clearSession();
    setUser(null);
    setStatus('signedOut');
    setNotice(null);
  }, [clearSession]);

  // Automatic inactivity timeout (15 minutes) for admin portal sessions.
  useEffect(() => {
    if (status !== 'signedIn') return;
    const IDLE_TIMEOUT_MS = 15 * 60 * 1000;
    let timer: ReturnType<typeof setTimeout> | null = null;
    let lastActivity = Date.now();
    let signedOut = false;

    const handleIdleTimeout = () => {
      if (signedOut) return;
      signedOut = true;
      const refreshToken = refreshRef.current;
      if (refreshToken) void logoutRequest(refreshToken).catch(() => undefined);
      clearSession();
      setUser(null);
      setStatus('signedOut');
      setNotice('Signed out after 15 minutes of inactivity. Sign in again.');
    };

    // Timers stop while a laptop sleeps, so the clock decides, not the timer.
    const signOutIfIdle = () => {
      if (Date.now() - lastActivity >= IDLE_TIMEOUT_MS) handleIdleTimeout();
    };

    const resetTimer = () => {
      signOutIfIdle();
      if (signedOut) return;
      lastActivity = Date.now();
      if (timer) clearTimeout(timer);
      timer = setTimeout(handleIdleTimeout, IDLE_TIMEOUT_MS);
    };

    const events: (keyof WindowEventMap)[] = [
      'mousemove',
      'mousedown',
      'keydown',
      'touchstart',
      'scroll',
    ];
    for (const evt of events) {
      window.addEventListener(evt, resetTimer, { passive: true });
    }
    document.addEventListener('visibilitychange', signOutIfIdle);
    resetTimer();

    return () => {
      if (timer) clearTimeout(timer);
      document.removeEventListener('visibilitychange', signOutIfIdle);
      for (const evt of events) {
        window.removeEventListener(evt, resetTimer);
      }
    };
  }, [clearSession, status]);

  const updateUserProfile = useCallback((profile: UserProfile) => {
    setUser(profile);
  }, []);

  const applyFreshAuth = useCallback(
    async (auth: AuthResponse) => {
      applySession({ accessToken: auth.token, refreshToken: auth.refreshToken });
      const me = await fetchMe();
      setUser(me);
    },
    [applySession]
  );

  const permissions = user?.adminPermissions ?? [];
  const isSuperAdmin = user?.role === 'Admin' && permissions.includes('super_admin');

  const hasPermission = useCallback(
    (permission: string) => {
      if (!user || user.role !== 'Admin') return false;
      if (isSuperAdmin) return true;
      return permissions.includes(permission);
    },
    [isSuperAdmin, permissions, user]
  );

  return (
    <AuthContext.Provider
      value={{
        status,
        user,
        accessToken,
        getAccessToken: readAccessToken,
        notice,
        isSuperAdmin,
        hasPermission,
        updateUserProfile,
        applyFreshAuth,
        signIn,
        signOut,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider.');
  return value;
}
