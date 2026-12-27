import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { LevelBadge } from '../../components/LevelBadge';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchAdminUser,
  fetchAdminUsers,
  fetchUserDueDiligence,
  fetchUserSecurity,
  type AdminProfileChange,
  type AdminUserDetail,
  type AdminUserSummary,
  type DueDiligenceStatus,
  type PagedResponse,
  type UserSecurityOverview,
} from '../../shared/api/client';
import { isAlertEvent, locationUrl } from '../../shared/security';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { useAuth } from '../auth/AuthContext';
import { TailorDebtPanel } from '../payouts/TailorDebtPanel';
import { ScanQuotaPanel } from './ScanQuotaPanel';

const USER_COLUMNS: CsvColumn<AdminUserSummary>[] = [
  { header: 'User ID', value: (u) => u.userId },
  { header: 'Full Name', value: (u) => u.fullName },
  { header: 'Email', value: (u) => u.email },
  { header: 'Role', value: (u) => u.role },
  { header: 'Phone Number', value: (u) => u.phoneNumber ?? '' },
  { header: 'Gender', value: (u) => u.gender ?? '' },
  { header: 'Profile Updates', value: (u) => u.profileUpdateCount ?? 0 },
  { header: 'Last Profile Update (UTC)', value: (u) => u.lastProfileUpdatedAtUtc ?? '' },
  { header: 'Joined (UTC)', value: (u) => u.createdAtUtc },
  { header: 'Joined (Local)', value: (u) => new Date(u.createdAtUtc).toLocaleDateString() },
];

const PROFILE_CHANGE_COLUMNS: CsvColumn<AdminProfileChange>[] = [
  { header: 'Change ID', value: (c) => c.id },
  { header: 'Field', value: (c) => formatFieldLabel(c.fieldName) },
  { header: 'Previous Value', value: (c) => c.oldValue ?? '' },
  { header: 'New Value', value: (c) => c.newValue ?? '' },
  { header: 'Changed By', value: (c) => c.changedByUserId },
  { header: 'Changed At (UTC)', value: (c) => c.changedAtUtc },
];

function formatFieldLabel(fieldName: string): string {
  switch (fieldName) {
    case 'FullName':
      return 'Full name';
    case 'PhoneNumber':
      return 'Phone number';
    case 'Gender':
      return 'Gender';
    case 'ProfilePhoto':
      return 'Profile photo';
    case 'JobTitle':
      return 'Job title';
    case 'Department':
      return 'Department';
    default:
      return fieldName;
  }
}

function initialsFor(name: string, email: string): string {
  const parts = (name || email).trim().split(/\s+/).filter(Boolean);
  if (parts.length >= 2) return `${parts[0][0]}${parts[1][0]}`.toUpperCase();
  return (parts[0]?.slice(0, 2) || 'TF').toUpperCase();
}

function UserAvatar({
  photoUrl,
  name,
  email,
  size = 32,
}: {
  photoUrl?: string | null;
  name: string;
  email: string;
  size?: number;
}) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  if (photoUrl && photoUrl !== failedUrl) {
    return (
      <img
        src={photoUrl}
        alt={name}
        onError={() => setFailedUrl(photoUrl)}
        style={{
          width: size,
          height: size,
          borderRadius: '50%',
          objectFit: 'cover',
          flexShrink: 0,
          border: '1px solid var(--tf-border)',
        }}
      />
    );
  }
  return (
    <span
      aria-hidden="true"
      style={{
        width: size,
        height: size,
        borderRadius: '50%',
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        fontSize: Math.max(11, Math.round(size * 0.38)),
        fontWeight: 600,
        background: 'var(--tf-oxblood)',
        color: 'var(--tf-champagne)',
        flexShrink: 0,
      }}
    >
      {initialsFor(name, email)}
    </span>
  );
}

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

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function UserDirectory() {
  const [role, setRole] = useState('All');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const debouncedSearch = useDebouncedValue(search.trim(), SEARCH_DEBOUNCE_MS);
  const [result, setResult] = useState<PagedResponse<AdminUserSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [params, setParams] = useSearchParams();
  const selectedId = params.get('user');

  const select = (userId: string | null) => {
    const next = new URLSearchParams(params);
    if (userId) next.set('user', userId);
    else next.delete('user');
    setParams(next, { replace: true });
  };

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAdminUsers({
        role: role === 'All' ? undefined : role,
        search: debouncedSearch || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [role, debouncedSearch, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch]);

  useEffect(() => {
    void load();
  }, [load]);

  const changeRole = (next: string) => {
    setRole(next);
    setPage(1);
  };

  const changeSearch = (next: string) => {
    setSearch(next);
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchAdminUsers({
          role: role === 'All' ? undefined : role,
          search: debouncedSearch || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [role, debouncedSearch]
  );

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
            <ExportButtons
              filename="tailorfit-users"
              columns={USER_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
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
                    <th>Gender</th>
                    <th>Updates</th>
                    <th>Joined</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((user) => (
                    <tr
                      key={user.userId}
                      className={user.userId === selectedId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => select(user.userId)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          select(user.userId);
                        }
                      }}
                    >
                      <td>
                        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 10 }}>
                          <UserAvatar photoUrl={user.profilePhotoUrl} name={user.fullName} email={user.email} size={30} />
                          <span>{user.fullName}</span>
                        </span>
                      </td>
                      <td>{user.email}</td>
                      <td>
                        <span className="tf-chip">{user.role}</span>
                      </td>
                      <td>{user.phoneNumber ?? '—'}</td>
                      <td>{user.gender ?? '—'}</td>
                      <td>
                        <span className="tf-chip">{user.profileUpdateCount ?? 0}</span>
                      </td>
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

      {selectedId && <UserDetailPanel key={selectedId} userId={selectedId} onClose={() => select(null)} />}
    </div>
  );
}

function UserDetailPanel({ userId, onClose }: { userId: string; onClose: () => void }) {
  const { hasPermission } = useAuth();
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
          <div style={{ display: 'flex', alignItems: 'center', gap: 12, marginBottom: 14 }}>
            <UserAvatar photoUrl={detail.profilePhotoUrl} name={detail.fullName} email={detail.email} size={56} />
            <div>
              <div style={{ fontWeight: 600, fontSize: 16 }}>{detail.fullName}</div>
              <div className="tf-muted" style={{ fontSize: 13 }}>{detail.email}</div>
            </div>
          </div>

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
            <dt>Gender</dt>
            <dd>{detail.gender ?? '—'}</dd>
            <dt>Profile updates</dt>
            <dd>
              <strong>{detail.profileUpdateCount ?? 0}</strong>
              {detail.lastProfileUpdatedAtUtc && (
                <span className="tf-muted"> · last {formatDate(detail.lastProfileUpdatedAtUtc)}</span>
              )}
            </dd>
            <dt>Joined</dt>
            <dd>{formatDate(detail.createdAtUtc)}</dd>
          </dl>

          <section>
            <div className="tf-section-head">
              <h4 className="tf-panel-heading">Profile change history</h4>
              {(detail.profileChanges?.length ?? 0) > 0 && (
                <ExportButtons
                  filename={`tailorfit-profile-changes-${detail.userId.toLowerCase()}`}
                  columns={PROFILE_CHANGE_COLUMNS}
                  loadRows={async () => detail.profileChanges ?? []}
                  count={detail.profileChanges?.length ?? 0}
                />
              )}
            </div>
            {!detail.profileChanges || detail.profileChanges.length === 0 ? (
              <p className="tf-muted">No profile changes recorded yet.</p>
            ) : (
              <ul className="tf-plain-list">
                {detail.profileChanges.map((change) => (
                  <li key={change.id} className="tf-event-row">
                    <div className="tf-inline-row">
                      <span className="tf-chip">{formatFieldLabel(change.fieldName)}</span>
                      <span className="tf-muted">{formatDate(change.changedAtUtc)}</span>
                    </div>
                    <div style={{ fontSize: 13, marginTop: 4 }}>
                      <span className="tf-muted">{change.oldValue ?? '(empty)'}</span>
                      {' → '}
                      <strong>{change.newValue ?? '(cleared)'}</strong>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <h4 className="tf-panel-heading">Terms accepted</h4>
          {detail.termsAccepted.length === 0 ? (
            <p className="tf-muted">No accepted terms recorded.</p>
          ) : (
            <ul className="tf-plain-list">
              {detail.termsAccepted.map((terms) => (
                <li key={`${terms.kind}-${terms.version}`}>
                  <strong>{terms.kind}</strong> v{terms.version}
                  <span className="tf-muted"> · {formatDate(terms.acceptedAtUtc)}</span>
                </li>
              ))}
            </ul>
          )}

          {hasPermission('users_kyc') && <ScanQuotaPanel userId={detail.userId} />}
          {detail.role === 'Tailor' && hasPermission('finance') && <TailorDebtPanel tailorUserId={detail.userId} />}
          <DueDiligenceSection userId={userId} />
          {hasPermission('compliance') && <SecuritySection userId={userId} />}
        </>
      )}
    </aside>
  );
}

function DueDiligenceSection({ userId }: { userId: string }) {
  const [status, setStatus] = useState<DueDiligenceStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setStatus(await fetchUserDueDiligence(userId));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load due diligence.');
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section>
      <h4 className="tf-panel-heading">Due diligence</h4>
      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={32} />
          <p>Loading due diligence…</p>
        </div>
      ) : error || !status ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'Due diligence could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <div className="tf-stack">
          <div className="tf-inline-row">
            <LevelBadge level={status.level} />
            {status.role === 'Rider' && (
              <span className="tf-muted">Can go online: {status.canRiderGoOnline ? 'yes' : 'no'}</span>
            )}
          </div>

          {status.missing.length > 0 ? (
            <ul className="tf-plain-list tf-missing-list">
              {status.missing.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          ) : (
            <p className="tf-muted">Nothing missing for this role.</p>
          )}

          <div>
            <div className="tf-mini-heading">Next of kin</div>
            {status.nextOfKin ? (
              <dl className="tf-detail-list">
                <dt>Name</dt>
                <dd>{status.nextOfKin.fullName}</dd>
                <dt>Relationship</dt>
                <dd>{status.nextOfKin.relationship}</dd>
                <dt>Phone</dt>
                <dd>{status.nextOfKin.phoneNumber}</dd>
                <dt>Address</dt>
                <dd>{status.nextOfKin.address}</dd>
              </dl>
            ) : (
              <p className="tf-muted">Not provided.</p>
            )}
          </div>

          <div>
            <div className="tf-mini-heading">Guarantors</div>
            {status.guarantors.length === 0 ? (
              <p className="tf-muted">No guarantors.</p>
            ) : (
              <ul className="tf-plain-list">
                {status.guarantors.map((guarantor) => (
                  <li key={guarantor.id}>
                    <div className="tf-inline-row">
                      <strong>{guarantor.fullName}</strong>
                      <span className={`tf-chip tf-chip-${guarantor.status.toLowerCase()}`}>{guarantor.status}</span>
                    </div>
                    <div className="tf-muted">
                      {guarantor.relationship} · {guarantor.idType}{' '}
                      <span className="tf-mono">{guarantor.idNumber}</span>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </section>
  );
}

function SecuritySection({ userId }: { userId: string }) {
  const [overview, setOverview] = useState<UserSecurityOverview | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setOverview(await fetchUserSecurity(userId));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load account security.');
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <section>
      <div className="tf-section-head">
        <h4 className="tf-panel-heading">Devices</h4>
        {overview?.isDormant && <span className="tf-chip tf-chip-warning">Dormant</span>}
      </div>
      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={32} />
          <p>Loading devices and sign-ins…</p>
        </div>
      ) : error || !overview ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'Account security could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <div className="tf-stack">
          <p className="tf-muted">Last active: {formatDate(overview.lastActiveAtUtc)}</p>

          {overview.devices.length === 0 ? (
            <p className="tf-muted">No devices recorded.</p>
          ) : (
            <ul className="tf-plain-list">
              {overview.devices.map((device) => (
                <li key={device.id}>
                  <div className="tf-inline-row">
                    <strong>{device.label}</strong>
                    <span className="tf-mono">{device.id}</span>
                  </div>
                  <div className="tf-muted">
                    First seen {formatDate(device.firstSeenAtUtc)} · last seen {formatDate(device.lastSeenAtUtc)}
                  </div>
                  <div className="tf-muted">
                    IP {device.lastIpAddress ?? '—'} · {device.lastCountry ?? 'Unknown country'}
                  </div>
                </li>
              ))}
            </ul>
          )}

          <div className="tf-section-head">
            <h4 className="tf-panel-heading">Recent sign-ins and alerts</h4>
            <Link
              className="tf-table-link"
              to={`/compliance?tab=alerts&userId=${encodeURIComponent(userId)}`}
            >
              See all
            </Link>
          </div>

          {overview.recentEvents.length === 0 ? (
            <p className="tf-muted">No security events recorded.</p>
          ) : (
            <ul className="tf-plain-list">
              {overview.recentEvents.map((event) => {
                const map = locationUrl(event.latitude, event.longitude);
                return (
                  <li key={event.id} className="tf-event-row">
                    <div className="tf-inline-row">
                      {isAlertEvent(event.type) ? (
                        <span className="tf-chip tf-chip-warning">{event.type}</span>
                      ) : (
                        <span className="tf-chip">{event.type}</span>
                      )}
                      <span className="tf-muted">{formatDate(event.createdAtUtc)}</span>
                    </div>
                    <div className="tf-muted">
                      {event.country ?? 'Unknown country'} · {event.ipAddress ?? 'No IP'}
                      {event.deviceLabel ? ` · ${event.deviceLabel}` : ''}
                      {map && (
                        <>
                          {' · '}
                          <a href={map} target="_blank" rel="noopener noreferrer">
                            Map
                          </a>
                        </>
                      )}
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
        </div>
      )}
    </section>
  );
}
