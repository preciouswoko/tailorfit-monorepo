import { useEffect, useState } from 'react';
import * as signalR from '@microsoft/signalr';

export interface RealtimeNotification {
  id: string;
  targetRole: string;
  title: string;
  body: string;
  createdAtUtc: string;
}

export function useTailorFitRealtime(accessToken: string | null, hubUrl = '/hubs/tailorfit') {
  const [connected, setConnected] = useState(false);
  const [notifications, setNotifications] = useState<RealtimeNotification[]>([]);

  useEffect(() => {
    if (!accessToken) {
      setConnected(false);
      return;
    }

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => accessToken })
      .withAutomaticReconnect()
      .build();

    conn.on('NotificationReceived', (payload: RealtimeNotification) => {
      setNotifications((prev) => [payload, ...prev]);
    });

    conn
      .start()
      .then(() => setConnected(true))
      .catch(() => setConnected(false));

    return () => {
      conn.stop();
    };
  }, [accessToken, hubUrl]);

  return { connected, notifications };
}
