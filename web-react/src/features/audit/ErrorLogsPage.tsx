import { useCallback, useEffect, useRef, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  fetchSystemErrorLogs,
  fetchSystemErrorSummary,
  resolveSystemErrorLog,
  type SystemErrorLogEntry,
  type SystemErrorSummary,
} from '../../shared/api/errorLogs';

const PAGE_SIZE = 25;
const SOURCES = ['All', 'Api', 'Mobile', 'Worker', 'Web'] as const;

export function ErrorLogsPage() {
  const [source, setSource] = useState<(typeof SOURCES)[number]>('All');
  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [unresolvedOnly, setUnresolvedOnly] = useState(false);
  const [page, setPage] = useState(1);

  const [summary, setSummary] = useState<SystemErrorSummary | null>(null);
  const [result, setResult] = useState<PagedResponse<SystemErrorLogEntry> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [resolvingId, setResolvingId] = useState<string | null>(null);

  const seqRef = useRef(0);

  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(search.trim()), 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    setPage(1);
  }, [source, debouncedSearch, unresolvedOnly]);

  const load = useCallback(async () => {
    const seq = ++seqRef.current;
    setLoading(true);
    setError(null);
    try {
      const [listData, summaryData] = await Promise.all([
        fetchSystemErrorLogs({
          source: source === 'All' ? undefined : source,
          search: debouncedSearch || undefined,
          unresolvedOnly,
          page,
          pageSize: PAGE_SIZE,
        }),
        fetchSystemErrorSummary(),
      ]);
      if (seq !== seqRef.current) return;
      setResult(listData);
      setSummary(summaryData);
    } catch (err) {
      if (seq !== seqRef.current) return;
      setError(err instanceof Error ? err.message : 'Could not load error logs.');
    } finally {
      if (seq === seqRef.current) setLoading(false);
    }
  }, [source, debouncedSearch, unresolvedOnly, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleResolve = async (id: string) => {
    setResolvingId(id);
    try {
      await resolveSystemErrorLog(id);
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not resolve error log.');
    } finally {
      setResolvingId(null);
    }
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
      {summary && (
        <section className="tf-stats-grid" aria-label="Error summary">
          <div className="tf-stat-card">
            <div className="tf-stat-label">Errors (24h)</div>
            <div className="tf-stat-value">{summary.last24Hours}</div>
          </div>
          <div className="tf-stat-card">
            <div className="tf-stat-label">Unresolved</div>
            <div className="tf-stat-value">{summary.unresolved}</div>
          </div>
          <div className="tf-stat-card">
            <div className="tf-stat-label">Server 5xx (24h)</div>
            <div className="tf-stat-value">{summary.serverErrors24h}</div>
          </div>
          <div className="tf-stat-card">
            <div className="tf-stat-label">Auth Failures (24h)</div>
            <div className="tf-stat-value">{summary.authErrors24h}</div>
          </div>
          <div className="tf-stat-card">
            <div className="tf-stat-label">Affected Users (24h)</div>
            <div className="tf-stat-value">{summary.affectedUsers24h}</div>
          </div>
        </section>
      )}

      <section className="tf-card">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Source</span>
            <select
              className="tf-select"
              value={source}
              onChange={(e) => setSource(e.target.value as (typeof SOURCES)[number])}
            >
              {SOURCES.map((s) => (
                <option key={s} value={s}>
                  {s}
                </option>
              ))}
            </select>
          </label>

          <label className="tf-field tf-field-grow">
            <span>Search user email, route, message, or trace id</span>
            <input
              className="tf-input"
              type="search"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="e.g. okerealex79@gmail.com, /api/auth/login, scan…"
            />
          </label>

          <label
            className="tf-field tf-field-inline"
            style={{ flexDirection: 'row', alignItems: 'center', gap: '0.45rem', cursor: 'pointer' }}
          >
            <input
              type="checkbox"
              checked={unresolvedOnly}
              onChange={(e) => setUnresolvedOnly(e.target.checked)}
            />
            <span>Unresolved only</span>
          </label>

          <button className="tf-button tf-button-secondary tf-button-inline" type="button" onClick={() => void load()}>
            Refresh
          </button>

          <span className="tf-pill tf-toolbar-count">{total} logs</span>
        </div>

        <p className="tf-muted tf-audit-note">
          Captures API errors, failed sign-ins, body-scan worker failures, and mobile client errors with affected user emails.
        </p>

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading error logs…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No error logs match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>When</th>
                  <th>Affected User</th>
                  <th>Source &amp; Status</th>
                  <th>Endpoint / Screen</th>
                  <th>Error Details</th>
                  <th>Status</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((entry) => {
                  const isServer = (entry.statusCode ?? 0) >= 500 || entry.severity === 'Error';
                  return (
                    <tr key={entry.id}>
                      <td>{new Date(entry.occurredAtUtc).toLocaleString()}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>
                          {entry.userEmail ?? entry.userId ?? 'Anonymous / Guest'}
                        </div>
                        <div className="tf-muted" style={{ fontSize: '0.8rem' }}>
                          {entry.userRole ? `${entry.userRole}` : 'Unauthenticated'}
                          {entry.userId ? ` · ${entry.userId}` : ''}
                        </div>
                      </td>
                      <td>
                        <span className={`tf-chip ${isServer ? 'tf-chip-danger' : ''}`}>
                          {entry.source}
                          {entry.statusCode ? ` · ${entry.statusCode}` : ''}
                        </span>
                        {entry.errorType && (
                          <div className="tf-muted tf-mono" style={{ fontSize: '0.78rem', marginTop: '0.25rem' }}>
                            {entry.errorType}
                          </div>
                        )}
                      </td>
                      <td>
                        <code className="tf-code">
                          {entry.method ? `${entry.method} ` : ''}
                          {entry.route ?? '—'}
                        </code>
                        {entry.platform && (
                          <div className="tf-muted" style={{ fontSize: '0.76rem', marginTop: '0.2rem' }}>
                            {entry.platform}
                            {entry.appVersion ? ` (${entry.appVersion})` : ''}
                          </div>
                        )}
                      </td>
                      <td className="tf-details-cell">
                        <div>{entry.message}</div>
                        {entry.traceId && (
                          <div className="tf-muted tf-mono" style={{ fontSize: '0.74rem', marginTop: '0.2rem' }}>
                            trace: {entry.traceId}
                          </div>
                        )}
                      </td>
                      <td>
                        {entry.resolvedAtUtc ? (
                          <span className="tf-chip">Resolved</span>
                        ) : (
                          <button
                            type="button"
                            className="tf-button tf-button-secondary tf-button-inline"
                            disabled={resolvingId === entry.id}
                            onClick={() => void handleResolve(entry.id)}
                          >
                            {resolvingId === entry.id ? 'Saving…' : 'Mark resolved'}
                          </button>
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
            onClick={() => setPage((p) => Math.max(1, p - 1))}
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
            onClick={() => setPage((p) => p + 1)}
          >
            Next
          </button>
        </div>
      </section>
    </div>
  );
}
