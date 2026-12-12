import { useEffect, useRef, useState } from 'react';
import * as signalR from '@microsoft/signalr';
import { realtimeHubUrl, refreshAccessToken } from '../shared/api/client';

export interface RealtimeNotification {
  id: string;
  targetRole: string;
  title: string;
  body: string;
  createdAtUtc: string;
}

/**
 * Keeps one hub connection for the signed-in session. The token is read through a getter, so a refresh does not
 * rebuild the connection; if the hub rejects an expired token, the hook refreshes once and restarts.
 */
export function useTailorFitRealtime(
  getAccessToken: () => string | null,
  hubUrl = realtimeHubUrl
) {
  const [connected, setConnected] = useState(false);
  const [notifications, setNotifications] = useState<RealtimeNotification[]>([]);
  const tokenRef = useRef(getAccessToken);
  tokenRef.current = getAccessToken;

  useEffect(() => {
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => tokenRef.current() ?? '' })
      .withAutomaticReconnect()
      .build();

    let disposed = false;
    let reconnectAttempt = 0;
    let retryTimer: ReturnType<typeof setTimeout> | null = null;

    const isAuthError = (err: unknown): boolean => {
      const msg = err instanceof Error ? err.message : String(err ?? '');
      return /\b401\b|unauthorized|status code '401'/i.test(msg);
    };

    const scheduleRetry = (): void => {
      if (disposed || retryTimer !== null) return;
      const delayMs = Math.min(30_000, 1000 * 2 ** Math.min(reconnectAttempt, 5));
      reconnectAttempt += 1;
      retryTimer = setTimeout(() => {
        retryTimer = null;
        void start(true);
      }, delayMs);
    };

    const start = async (allowRefresh: boolean): Promise<void> => {
      if (disposed) return;
      try {
        await conn.start();
        if (disposed) return;
        reconnectAttempt = 0;
        setConnected(true);
      } catch (err) {
        if (disposed) return;
        setConnected(false);
        if (allowRefresh && isAuthError(err)) {
          if (await refreshAccessToken()) {
            if (!disposed) await start(false);
            return;
          }
        }
        scheduleRetry();
      }
    };

    conn.on('NotificationReceived', (payload: RealtimeNotification) => {
      setNotifications((prev) => [payload, ...prev]);
    });
    conn.onreconnecting(() => setConnected(false));
    conn.onreconnected(() => {
      reconnectAttempt = 0;
      setConnected(true);
    });
    conn.onclose((err) => {
      if (disposed) return;
      setConnected(false);
      if (isAuthError(err)) {
        void refreshAccessToken().then((refreshed) => {
          if (disposed) return;
          if (refreshed) void start(false);
          else scheduleRetry();
        });
      } else {
        scheduleRetry();
      }
    });

    void start(true);

    return () => {
      disposed = true;
      if (retryTimer !== null) clearTimeout(retryTimer);
      void conn.stop();
    };
  }, [hubUrl]);

  return { connected, notifications };
}
