import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  fetchSystemErrorLogs,
  fetchSystemErrorSummary,
  resolveSystemErrorLog,
  type SystemErrorLogEntry,
  type SystemErrorSummary,
} from '../../shared/api/errorLogs';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { useAuth } from '../auth/AuthContext';

const PAGE_SIZE = 25;
const SOURCES = ['All', 'Api', 'Mobile', 'Worker', 'Web'] as const;
type SourceFilter = (typeof SOURCES)[number];

/**
 * Older obfuscated Flutter builds logged minified runtimeType names like "NMa".
 * Present a clear label instead of opaque minified symbols.
 */
function formatErrorType(entry: SystemErrorLogEntry): string | null {
  const raw = entry.errorType?.trim();
  if (!raw) return null;
  if (entry.source === 'Mobile' && raw.length <= 4 && /^[A-Za-z0-9_]+$/.test(raw)) {
    if (/reach|internet|network|timeout/i.test(entry.message)) return 'NetworkFailure';
    if (/expired|sign in|password|credential/i.test(entry.message)) return 'AuthFailure';
    return 'ClientFailure';
  }
  return raw;
}

function severityChipClass(entry: SystemErrorLogEntry): string {
  const code = entry.statusCode ?? 0;
  if (code >= 500 || entry.severity === 'Error') return 'tf-chip tf-chip-rejected';
  if (code >= 400 || entry.severity === 'Warning') return 'tf-chip tf-chip-warning';
  return 'tf-chip';
}

const ERROR_LOG_COLUMNS: CsvColumn<SystemErrorLogEntry>[] = [
  { header: 'Error ID', value: (e) => e.id },
  { header: 'Occurred (UTC)', value: (e) => e.occurredAtUtc },
  { header: 'Occurred (Local)', value: (e) => new Date(e.occurredAtUtc).toLocaleString() },
  { header: 'Source', value: (e) => e.source },
  { header: 'Severity', value: (e) => e.severity },
  { header: 'HTTP Status', value: (e) => e.statusCode ?? '' },
  { header: 'Error Type', value: (e) => formatErrorType(e) ?? '' },
  { header: 'Method', value: (e) => e.method ?? '' },
  { header: 'Route / Screen', value: (e) => e.route ?? '' },
  { header: 'Affected Email', value: (e) => e.userEmail ?? '' },
  { header: 'Affected User ID', value: (e) => e.userId ?? '' },
  { header: 'User Role', value: (e) => e.userRole ?? 'Unauthenticated' },
  { header: 'Platform', value: (e) => e.platform ?? '' },
  { header: 'App Version', value: (e) => e.appVersion ?? '' },
  { header: 'Message', value: (e) => e.message },
  { header: 'Trace ID', value: (e) => e.traceId ?? '' },
  { header: 'Status', value: (e) => (e.resolvedAtUtc ? 'Resolved' : 'Open') },
  { header: 'Resolved At (UTC)', value: (e) => e.resolvedAtUtc ?? '' },
];

export function ErrorLogsPage() {
  const { hasPermission } = useAuth();
  const [source, setSource] = useState<SourceFilter>('All');
  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [unresolvedOnly, setUnresolvedOnly] = useState(false);
  const [page, setPage] = useState(1);

  const [summary, setSummary] = useState<SystemErrorSummary | null>(null);
  const [result, setResult] = useState<PagedResponse<SystemErrorLogEntry> | null>(null);
  const [selected, setSelected] = useState<SystemErrorLogEntry | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [resolvingId, setResolvingId] = useState<string | null>(null);
  const [copiedTrace, setCopiedTrace] = useState(false);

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
      setSelected((prev) => {
        if (!prev) return null;
        return listData.items.find((item) => item.id === prev.id) ?? prev;
      });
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

  const handleCopyTrace = async (traceId: string) => {
    try {
      await navigator.clipboard.writeText(traceId);
      setCopiedTrace(true);
      window.setTimeout(() => setCopiedTrace(false), 1800);
    } catch {
      // Clipboard unavailable in insecure context
    }
  };

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchSystemErrorLogs({
          source: source === 'All' ? undefined : source,
          search: debouncedSearch || undefined,
          unresolvedOnly,
          page: p,
          pageSize: ps,
        })
      ),
    [source, debouncedSearch, unresolvedOnly]
  );

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  return (
    <div className="tf-stack" style={{ gap: '1.15rem' }}>
      {summary && (
        <section className="tf-kpi-grid" aria-label="Error summary">
          <button
            type="button"
            className={`tf-card tf-kpi tf-kpi-interactive${source === 'All' && !unresolvedOnly && !search ? ' is-active' : ''}`}
            onClick={() => {
              setSource('All');
              setUnresolvedOnly(false);
              setSearch('');
            }}
          >
            <span className="tf-kpi-label">Errors (24h)</span>
            <span className="tf-kpi-value">{summary.last24Hours.toLocaleString()}</span>
            <span className="tf-kpi-note">Total logged events across API, mobile &amp; workers</span>
          </button>

          <button
            type="button"
            className={`tf-card tf-kpi tf-kpi-interactive${unresolvedOnly ? ' is-active' : ''}`}
            onClick={() => setUnresolvedOnly((prev) => !prev)}
          >
            <span className="tf-kpi-label">Unresolved</span>
            <span className={`tf-kpi-value${summary.unresolved > 0 ? ' tf-kpi-danger' : ''}`}>
              {summary.unresolved.toLocaleString()}
            </span>
            <span className="tf-kpi-note">
              {unresolvedOnly ? 'Showing unresolved only (click to clear)' : 'Click to filter open issues'}
            </span>
          </button>

          <button
            type="button"
            className={`tf-card tf-kpi tf-kpi-interactive${source === 'Api' ? ' is-active' : ''}`}
            onClick={() => setSource((prev) => (prev === 'Api' ? 'All' : 'Api'))}
          >
            <span className="tf-kpi-label">Server 5xx (24h)</span>
            <span className={`tf-kpi-value${summary.serverErrors24h > 0 ? ' tf-kpi-danger' : ''}`}>
              {summary.serverErrors24h.toLocaleString()}
            </span>
            <span className="tf-kpi-note">Unhandled backend exceptions &amp; gateway errors</span>
          </button>

          <button
            type="button"
            className={`tf-card tf-kpi tf-kpi-interactive${search === '/login' ? ' is-active' : ''}`}
            onClick={() => setSearch((prev) => (prev === '/login' ? '' : '/login'))}
          >
            <span className="tf-kpi-label">Auth Failures (24h)</span>
            <span className="tf-kpi-value">{summary.authErrors24h.toLocaleString()}</span>
            <span className="tf-kpi-note">Sign-in, verification &amp; session errors</span>
          </button>

          <article className="tf-card tf-kpi tf-card-dark">
            <span className="tf-kpi-label">Affected Users (24h)</span>
            <span className="tf-kpi-value">{summary.affectedUsers24h.toLocaleString()}</span>
            <span className="tf-kpi-note">Distinct accounts that hit an error</span>
          </article>
        </section>
      )}

      <div className={`tf-split${selected ? ' has-panel' : ''}`}>
        <section className="tf-card">
          <div className="tf-filter-pills" role="group" aria-label="Quick source filter">
            {SOURCES.map((option) => (
              <button
                key={option}
                type="button"
                className={`tf-filter-pill${source === option ? ' is-active' : ''}`}
                onClick={() => setSource(option)}
              >
                {option === 'All' ? 'All sources' : option}
              </button>
            ))}
            <button
              type="button"
              className={`tf-filter-pill${unresolvedOnly ? ' is-active' : ''}`}
              onClick={() => setUnresolvedOnly((prev) => !prev)}
            >
              {unresolvedOnly ? '● Unresolved only' : 'Unresolved only'}
            </button>
          </div>

          <div className="tf-toolbar">
            <label className="tf-field tf-field-grow">
              <span>Search affected email, route, message, or trace id</span>
              <input
                className="tf-input"
                type="search"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="e.g. customer@example.com, /api/auth/login, scan…"
              />
            </label>

            <button
              className="tf-button tf-button-secondary tf-button-inline"
              type="button"
              disabled={loading}
              onClick={() => void load()}
            >
              Refresh
            </button>

            <ExportButtons
              filename="tailorfit-error-logs"
              columns={ERROR_LOG_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />

            <span className="tf-pill tf-toolbar-count">{total} logs</span>
          </div>

          <p className="tf-muted tf-audit-note">
            Click any row to inspect full details, copy the trace ID, or jump to the affected user profile.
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
                    <th>Source &amp; Type</th>
                    <th>Endpoint / Screen</th>
                    <th>Error Message</th>
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((entry) => {
                    const displayType = formatErrorType(entry);
                    const isSelected = selected?.id === entry.id;
                    return (
                      <tr
                        key={entry.id}
                        className={isSelected ? 'is-selected' : undefined}
                        tabIndex={0}
                        onClick={() => {
                          setSelected(entry);
                          setCopiedTrace(false);
                        }}
                        onKeyDown={(event) => {
                          if (event.key === 'Enter' || event.key === ' ') {
                            event.preventDefault();
                            setSelected(entry);
                            setCopiedTrace(false);
                          }
                        }}
                      >
                        <td style={{ whiteSpace: 'nowrap' }}>
                          <div>{new Date(entry.occurredAtUtc).toLocaleDateString()}</div>
                          <div className="tf-muted" style={{ fontSize: '0.78rem' }}>
                            {new Date(entry.occurredAtUtc).toLocaleTimeString()}
                          </div>
                        </td>
                        <td>
                          <div style={{ fontWeight: 600 }}>
                            {entry.userEmail ?? entry.userId ?? 'Anonymous / Guest'}
                          </div>
                          <div className="tf-muted" style={{ fontSize: '0.78rem' }}>
                            {entry.userRole ?? 'Unauthenticated'}
                          </div>
                        </td>
                        <td>
                          <span className={severityChipClass(entry)}>
                            {entry.source}
                            {entry.statusCode ? ` · ${entry.statusCode}` : ''}
                          </span>
                          {displayType && (
                            <div className="tf-muted tf-mono" style={{ fontSize: '0.76rem', marginTop: '0.25rem' }}>
                              {displayType}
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
                              {entry.appVersion ? ` v${entry.appVersion}` : ''}
                            </div>
                          )}
                        </td>
                        <td className="tf-details-cell">
                          <div className="tf-error-msg-preview">{entry.message}</div>
                          {entry.traceId && (
                            <div className="tf-muted tf-mono" style={{ fontSize: '0.73rem', marginTop: '0.25rem' }}>
                              trace: {entry.traceId.slice(0, 16)}…
                            </div>
                          )}
                        </td>
                        <td>
                          {entry.resolvedAtUtc ? (
                            <span className="tf-chip tf-chip-verified">Resolved</span>
                          ) : (
                            <button
                              type="button"
                              className="tf-button tf-button-secondary tf-button-inline tf-btn-compact"
                              disabled={resolvingId === entry.id}
                              onClick={(e) => {
                                e.stopPropagation();
                                void handleResolve(entry.id);
                              }}
                            >
                              {resolvingId === entry.id ? 'Saving…' : 'Resolve'}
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

        {selected && (
          <aside className="tf-card tf-panel tf-form-stack" aria-label="Error details">
            <div className="tf-section-head">
              <h3>Error detail</h3>
              <button className="tf-link-button" type="button" onClick={() => setSelected(null)}>
                Close
              </button>
            </div>

            <div className="tf-detail-title">
              <span className={severityChipClass(selected)}>
                {selected.source}
                {selected.statusCode ? ` · ${selected.statusCode}` : ''} · {selected.severity}
              </span>
              {selected.resolvedAtUtc ? (
                <span className="tf-chip tf-chip-verified">Resolved</span>
              ) : (
                <span className="tf-chip tf-chip-warning">Open</span>
              )}
            </div>

            <div className="tf-evidence">{selected.message}</div>

            <dl className="tf-detail-list">
              <dt>Occurred</dt>
              <dd>{new Date(selected.occurredAtUtc).toLocaleString()}</dd>

              <dt>Affected</dt>
              <dd>
                <div style={{ fontWeight: 600 }}>
                  {selected.userEmail ?? selected.userId ?? 'Anonymous / Guest'}
                </div>
                {selected.userEmail && !selected.userId && (
                  <div className="tf-muted">Typed in the app while signed out, so not verified.</div>
                )}
                <div className="tf-muted">{selected.userRole ?? 'Unauthenticated'}</div>
                {selected.userId && hasPermission('users_kyc') && (
                  <Link
                    className="tf-table-link tf-mono"
                    to={`/users?user=${encodeURIComponent(selected.userId)}`}
                  >
                    View account ({selected.userId})
                  </Link>
                )}
              </dd>

              <dt>Endpoint</dt>
              <dd>
                <code className="tf-code">
                  {selected.method ? `${selected.method} ` : ''}
                  {selected.route ?? '—'}
                </code>
              </dd>

              <dt>Error type</dt>
              <dd className="tf-mono">{formatErrorType(selected) ?? '—'}</dd>

              {selected.platform && (
                <>
                  <dt>Client</dt>
                  <dd>
                    {selected.platform}
                    {selected.appVersion ? ` v${selected.appVersion}` : ''}
                  </dd>
                </>
              )}

              {selected.traceId && (
                <>
                  <dt>Trace ID</dt>
                  <dd>
                    <div className="tf-copy-row">
                      <span className="tf-mono">{selected.traceId}</span>
                      <button
                        type="button"
                        className="tf-link-button"
                        onClick={() => void handleCopyTrace(selected.traceId!)}
                      >
                        {copiedTrace ? 'Copied' : 'Copy'}
                      </button>
                    </div>
                  </dd>
                </>
              )}

              {selected.resolvedAtUtc && (
                <>
                  <dt>Resolved</dt>
                  <dd>{new Date(selected.resolvedAtUtc).toLocaleString()}</dd>
                </>
              )}
            </dl>

            {!selected.resolvedAtUtc && (
              <div className="tf-decision">
                <button
                  type="button"
                  className="tf-button"
                  disabled={resolvingId === selected.id}
                  onClick={() => void handleResolve(selected.id)}
                >
                  {resolvingId === selected.id ? 'Marking resolved…' : 'Mark as resolved'}
                </button>
              </div>
            )}
          </aside>
        )}
      </div>
    </div>
  );
}
