import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchSecurityEvents,
  type PagedResponse,
  type SecurityEvent,
  type SecurityEventType,
} from '../../shared/api/client';
import { ALERT_EVENT_TYPES, SECURITY_EVENT_TYPES, isAlertEvent, locationUrl } from '../../shared/security';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';

const SECURITY_EVENT_COLUMNS: CsvColumn<SecurityEvent>[] = [
  { header: 'Event ID', value: (e) => e.id },
  { header: 'Time (UTC)', value: (e) => e.createdAtUtc },
  { header: 'Time (Local)', value: (e) => new Date(e.createdAtUtc).toLocaleString() },
  { header: 'User ID', value: (e) => e.userId },
  { header: 'Event Type', value: (e) => e.type },
  { header: 'Country', value: (e) => e.country ?? '' },
  { header: 'IP Address', value: (e) => e.ipAddress ?? '' },
  { header: 'Device', value: (e) => e.deviceLabel ?? '' },
  { header: 'Latitude', value: (e) => e.latitude ?? '' },
  { header: 'Longitude', value: (e) => e.longitude ?? '' },
];

const PAGE_SIZE = 20;
const USER_FILTER_DEBOUNCE_MS = 300;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}

export function SecurityAlerts({ initialUserId = '' }: { initialUserId?: string }) {
  const [alertsOnly, setAlertsOnly] = useState(false);
  const [type, setType] = useState<string>('All');
  const [userId, setUserId] = useState(initialUserId);
  const [page, setPage] = useState(1);
  const debouncedUserId = useDebouncedValue(userId.trim(), USER_FILTER_DEBOUNCE_MS);
  const [result, setResult] = useState<PagedResponse<SecurityEvent> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchSecurityEvents({
        type: type === 'All' ? undefined : type,
        userId: debouncedUserId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load security events.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [type, debouncedUserId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedUserId]);

  useEffect(() => {
    void load();
  }, [load]);

  const toggleAlertsOnly = (checked: boolean) => {
    setAlertsOnly(checked);
    setPage(1);
    if (checked && !ALERT_EVENT_TYPES.includes(type as SecurityEventType)) {
      setType('NewDevice');
    }
  };

  const changeType = (next: string) => {
    setType(next);
    setPage(1);
  };

  const changeUserId = (next: string) => {
    setUserId(next);
  };

  const types: SecurityEventType[] = alertsOnly ? ALERT_EVENT_TYPES : SECURITY_EVENT_TYPES;
  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchSecurityEvents({
          type: type === 'All' ? undefined : type,
          userId: debouncedUserId || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [type, debouncedUserId]
  );

  return (
    <div className="tf-card">
      <div className="tf-toolbar">
        <label className="tf-field tf-field-inline">
          <span>Type</span>
          <select className="tf-select" value={type} onChange={(event) => changeType(event.target.value)}>
            {!alertsOnly && <option value="All">All</option>}
            {types.map((option) => (
              <option key={option} value={option}>
                {option}
              </option>
            ))}
          </select>
        </label>
        <label className="tf-check-row tf-toolbar-check">
          <input
            type="checkbox"
            checked={alertsOnly}
            onChange={(event) => toggleAlertsOnly(event.target.checked)}
          />
          <span>Alerts only</span>
        </label>
        <label className="tf-field tf-field-grow">
          <span>User id</span>
          <input
            className="tf-input"
            type="search"
            value={userId}
            onChange={(event) => changeUserId(event.target.value)}
            placeholder="USR-…"
          />
        </label>
        <ExportButtons
          filename="tailorfit-security-events"
          columns={SECURITY_EVENT_COLUMNS}
          loadRows={loadAllForExport}
          disabled={loading}
          count={total}
        />
        <span className="tf-pill tf-toolbar-count">{total} events</span>
      </div>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={40} />
          <p>Loading security events…</p>
        </div>
      ) : error ? (
        <div className="tf-inline-state" role="alert">
          <p>{error}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : !result || result.items.length === 0 ? (
        <p className="tf-empty">No security events match these filters.</p>
      ) : (
        <div className="tf-table-wrap">
          <table className="tf-table">
            <thead>
              <tr>
                <th>Time</th>
                <th>User</th>
                <th>Type</th>
                <th>Country</th>
                <th>IP</th>
                <th>Device</th>
                <th>Location</th>
              </tr>
            </thead>
            <tbody>
              {result.items.map((event) => {
                const map = locationUrl(event.latitude, event.longitude);
                return (
                  <tr key={event.id}>
                    <td>{new Date(event.createdAtUtc).toLocaleString()}</td>
                    <td>
                      <Link className="tf-table-link" to={`/users?user=${encodeURIComponent(event.userId)}`}>
                        {event.userId}
                      </Link>
                    </td>
                    <td>
                      {isAlertEvent(event.type) ? (
                        <span className="tf-chip tf-chip-warning">{event.type}</span>
                      ) : (
                        <span className="tf-chip">{event.type}</span>
                      )}
                    </td>
                    <td>{event.country ?? '—'}</td>
                    <td className="tf-mono">{event.ipAddress ?? '—'}</td>
                    <td>{event.deviceLabel ?? '—'}</td>
                    <td>
                      {map ? (
                        <a href={map} target="_blank" rel="noopener noreferrer">
                          Map
                        </a>
                      ) : (
                        '—'
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <div className="tf-pager">
        <button
          className="tf-button tf-button-secondary tf-button-inline"
          type="button"
          disabled={page <= 1 || loading}
          onClick={() => setPage((current) => Math.max(1, current - 1))}
        >
          Previous
        </button>
        <span>
          Page {page} of {lastPage}
        </span>
        <button
          className="tf-button tf-button-secondary tf-button-inline"
          type="button"
          disabled={page >= lastPage || loading}
          onClick={() => setPage((current) => current + 1)}
        >
          Next
        </button>
      </div>
    </div>
  );
}
