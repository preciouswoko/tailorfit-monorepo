import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchAdminUser,
  fetchAdminUsers,
  type AdminUserDetail,
  type AdminUserSummary,
  type PagedResponse,
} from '../../shared/api/client';

const ROLES = ['All', 'Customer', 'Tailor', 'Rider', 'Admin'];
const PAGE_SIZE = 20;
const SEARCH_DEBOUNCE_MS = 300;

function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : 'Could not load the user directory.';
}

export function UserDirectory() {
  const [role, setRole] = useState('All');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const debouncedSearch = useDebouncedValue(search.trim(), SEARCH_DEBOUNCE_MS);
  const [result, setResult] = useState<PagedResponse<AdminUserSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(
        await fetchAdminUsers({
          role: role === 'All' ? undefined : role,
          search: debouncedSearch || undefined,
          page,
          pageSize: PAGE_SIZE,
        })
      );
    } catch (err) {
      setError(errorText(err));
    } finally {
      setLoading(false);
    }
  }, [role, debouncedSearch, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const changeRole = (next: string) => {
    setRole(next);
    setPage(1);
  };

  const changeSearch = (next: string) => {
    setSearch(next);
    setPage(1);
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  return (
    <div className={`tf-split${selectedId ? ' has-panel' : ''}`}>
      <div>
        <div className="tf-card">
          <div className="tf-toolbar">
            <label className="tf-field tf-field-inline">
              <span>Role</span>
              <select className="tf-select" value={role} onChange={(event) => changeRole(event.target.value)}>
                {ROLES.map((option) => (
                  <option key={option} value={option}>
                    {option}
                  </option>
                ))}
              </select>
            </label>
            <label className="tf-field tf-field-grow">
              <span>Search</span>
              <input
                className="tf-input"
                type="search"
                value={search}
                onChange={(event) => changeSearch(event.target.value)}
                placeholder="Email, full name or phone"
              />
            </label>
            <span className="tf-pill tf-toolbar-count">{total} accounts</span>
          </div>

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the directory…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No accounts match these filters.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Name</th>
                    <th>Email</th>
                    <th>Role</th>
                    <th>Phone</th>
                    <th>Joined</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((user) => (
                    <tr
                      key={user.userId}
                      className={user.userId === selectedId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setSelectedId(user.userId)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setSelectedId(user.userId);
                        }
                      }}
                    >
                      <td>{user.fullName}</td>
                      <td>{user.email}</td>
                      <td>
                        <span className="tf-chip">{user.role}</span>
                      </td>
                      <td>{user.phoneNumber ?? '—'}</td>
                      <td>{new Date(user.createdAtUtc).toLocaleDateString()}</td>
                    </tr>
                  ))}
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
      </div>

      {selectedId && (
        <UserDetailPanel key={selectedId} userId={selectedId} onClose={() => setSelectedId(null)} />
      )}
    </div>
  );
}

function UserDetailPanel({ userId, onClose }: { userId: string; onClose: () => void }) {
  const [detail, setDetail] = useState<AdminUserDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setDetail(await fetchAdminUser(userId));
    } catch (err) {
      setError(errorText(err));
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <aside className="tf-card tf-panel" aria-label="Account detail">
      <div className="tf-section-head">
        <h3>Account detail</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={36} />
          <p>Loading the account…</p>
        </div>
      ) : error || !detail ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'The account could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <>
          <dl className="tf-detail-list">
            <dt>Name</dt>
            <dd>{detail.fullName}</dd>
            <dt>Email</dt>
            <dd>{detail.email}</dd>
            <dt>Role</dt>
            <dd>
              <span className="tf-chip">{detail.role}</span>
            </dd>
            <dt>Phone</dt>
            <dd>{detail.phoneNumber ?? '—'}</dd>
            <dt>Joined</dt>
            <dd>{new Date(detail.createdAtUtc).toLocaleString()}</dd>
          </dl>

          <h4 className="tf-panel-heading">Terms accepted</h4>
          {detail.termsAccepted.length === 0 ? (
            <p className="tf-muted">No accepted terms recorded.</p>
          ) : (
            <ul className="tf-plain-list">
              {detail.termsAccepted.map((terms) => (
                <li key={`${terms.kind}-${terms.version}`}>
                  <strong>{terms.kind}</strong> v{terms.version}
                  <span className="tf-muted"> · {new Date(terms.acceptedAtUtc).toLocaleString()}</span>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </aside>
  );
}
