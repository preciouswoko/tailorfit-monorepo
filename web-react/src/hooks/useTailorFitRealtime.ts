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
    let refreshedForFailure = false;

    const start = async (): Promise<void> => {
      try {
        await conn.start();
        if (disposed) return;
        refreshedForFailure = false;
        setConnected(true);
      } catch {
        if (disposed) return;
        setConnected(false);
        await recoverFromAuthFailure();
      }
    };

    // At most one refresh per failure episode; a successful start resets the guard.
    const recoverFromAuthFailure = async (): Promise<void> => {
      if (disposed || refreshedForFailure) return;
      refreshedForFailure = true;
      if (await refreshAccessToken()) {
        if (!disposed) await start();
      }
    };

    conn.on('NotificationReceived', (payload: RealtimeNotification) => {
      setNotifications((prev) => [payload, ...prev]);
    });
    conn.onreconnecting(() => setConnected(false));
    conn.onreconnected(() => {
      refreshedForFailure = false;
      setConnected(true);
    });
    conn.onclose(() => {
      if (disposed) return;
      setConnected(false);
      void recoverFromAuthFailure();
    });

    void start();

    return () => {
      disposed = true;
      void conn.stop();
    };
  }, [hubUrl]);

  return { connected, notifications };
}
