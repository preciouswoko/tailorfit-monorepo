import { useCallback, useEffect, useRef, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  addBlacklistEntry,
  fetchBlacklist,
  removeBlacklistEntry,
  type BlacklistEntry,
  type BlacklistKind,
  type PagedResponse,
} from '../../shared/api/client';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';

const BLACKLIST_COLUMNS: CsvColumn<BlacklistEntry>[] = [
  { header: 'Entry ID', value: (b) => b.id },
  { header: 'Kind', value: (b) => b.kind },
  { header: 'Value', value: (b) => b.value },
  { header: 'Reason', value: (b) => b.reason },
  { header: 'Evidence', value: (b) => b.evidence ?? '' },
  { header: 'Status', value: (b) => (b.removedAtUtc ? 'Removed' : 'Active') },
  { header: 'Added By', value: (b) => b.createdBy },
  { header: 'Added (UTC)', value: (b) => b.createdAtUtc },
  { header: 'Removed By', value: (b) => b.removedBy ?? '' },
  { header: 'Removed (UTC)', value: (b) => b.removedAtUtc ?? '' },
  { header: 'Removal Reason', value: (b) => b.removalReason ?? '' },
];

const KINDS: BlacklistKind[] = ['Email', 'Phone', 'IdNumber', 'Device', 'BankAccount'];
const PAGE_SIZE = 20;
const SEARCH_DEBOUNCE_MS = 300;
/** BlacklistEntry.MaxReasonLength on the API. */
const REASON_MAX = 500;
/** BlacklistEntry.MaxEvidenceLength on the API. */
const EVIDENCE_MAX = 2000;

const VALUE_HINTS: Record<BlacklistKind, string> = {
  Email: 'The email address, for example name@example.com.',
  Phone: 'A phone number in +234 format, for example +2348012345678.',
  IdNumber: 'The ID number exactly as the user gave it.',
  Device: 'An app device id from a user’s device list on their account detail.',
  BankAccount: 'The bank account number.',
};

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}

type Panel = { kind: 'add' } | { kind: 'entry'; entry: BlacklistEntry } | null;

export function Blacklist() {
  const [kind, setKind] = useState('All');
  const [search, setSearch] = useState('');
  const [includeRemoved, setIncludeRemoved] = useState(false);
  const [page, setPage] = useState(1);
  const debouncedSearch = useDebouncedValue(search.trim(), SEARCH_DEBOUNCE_MS);
  const [result, setResult] = useState<PagedResponse<BlacklistEntry> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchBlacklist({
        kind: kind === 'All' ? undefined : kind,
        search: debouncedSearch || undefined,
        includeRemoved,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load the blacklist.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [kind, debouncedSearch, includeRemoved, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch]);

  useEffect(() => {
    void load();
  }, [load]);

  const changeKind = (next: string) => {
    setKind(next);
    setPage(1);
  };

  const changeSearch = (next: string) => {
    setSearch(next);
  };

  const handleSaved = (message: string) => {
    setNotice(message);
    setPanel(null);
    void load();
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchBlacklist({
          kind: kind === 'All' ? undefined : kind,
          search: debouncedSearch || undefined,
          includeRemoved,
          page: p,
          pageSize: ps,
        })
      ),
    [kind, debouncedSearch, includeRemoved]
  );

  return (
    <div className={`tf-split${panel ? ' has-panel' : ''}`}>
      <div>
        <div className="tf-card">
          <div className="tf-toolbar">
            <label className="tf-field tf-field-inline">
              <span>Kind</span>
              <select className="tf-select" value={kind} onChange={(event) => changeKind(event.target.value)}>
                <option value="All">All</option>
                {KINDS.map((option) => (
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
                placeholder="Value or reason"
              />
            </label>
            <label className="tf-check-row tf-toolbar-check">
              <input
                type="checkbox"
                checked={includeRemoved}
                onChange={(event) => {
                  setIncludeRemoved(event.target.checked);
                  setPage(1);
                }}
              />
              <span>Include removed</span>
            </label>
            <button
              className="tf-button tf-button-inline"
              type="button"
              onClick={() => {
                setPanel({ kind: 'add' });
                setNotice(null);
              }}
            >
              Add to blacklist
            </button>
            <ExportButtons
              filename="tailorfit-blacklist"
              columns={BLACKLIST_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
            <span className="tf-pill tf-toolbar-count">{total} entries</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the blacklist…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No blacklist entries match these filters.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Kind</th>
                    <th>Value</th>
                    <th>Reason</th>
                    <th>Added</th>
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((entry) => (
                    <tr
                      key={entry.id}
                      className={panel?.kind === 'entry' && panel.entry.id === entry.id ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setPanel({ kind: 'entry', entry })}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setPanel({ kind: 'entry', entry });
                        }
                      }}
                    >
                      <td>
                        <span className="tf-chip">{entry.kind}</span>
                      </td>
                      <td className="tf-mono">{entry.value}</td>
                      <td>{entry.reason}</td>
                      <td>
                        <span className="tf-mono">{entry.createdBy}</span>
                        <div className="tf-muted">{formatDate(entry.createdAtUtc)}</div>
                      </td>
                      <td>
                        {entry.removedAtUtc ? (
                          <span className="tf-chip tf-chip-rejected">Removed</span>
                        ) : (
                          <span className="tf-chip tf-chip-verified">Active</span>
                        )}
                        {entry.removedAtUtc && (
                          <div className="tf-muted">
                            by {entry.removedBy ?? 'unknown'} on {formatDate(entry.removedAtUtc)}
                          </div>
                        )}
                      </td>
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

      {panel?.kind === 'add' && <AddPanel onClose={() => setPanel(null)} onSaved={handleSaved} />}
      {panel?.kind === 'entry' && (
        <EntryPanel key={panel.entry.id} entry={panel.entry} onClose={() => setPanel(null)} onSaved={handleSaved} />
      )}
    </div>
  );
}

function AddPanel({ onClose, onSaved }: { onClose: () => void; onSaved: (message: string) => void }) {
  const [kind, setKind] = useState<BlacklistKind>('Email');
  const [value, setValue] = useState('');
  const [reason, setReason] = useState('');
  const [evidence, setEvidence] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const canSubmit = value.trim().length > 0 && reason.trim().length > 0;

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const entry = await addBlacklistEntry({
        kind,
        value: value.trim(),
        reason: reason.trim(),
        evidence: evidence.trim() || null,
      });
      onSaved(`${entry.value} was added to the blacklist.`);
    } catch (err) {
      const message = errorText(err, 'The entry could not be saved.');
      setError(/already blacklisted/i.test(message) ? 'Already blacklisted.' : message);
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="Add to blacklist">
      <div className="tf-section-head">
        <h3>Add to blacklist</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <label className="tf-field">
        <span>Kind</span>
        <select
          className="tf-select"
          value={kind}
          onChange={(event) => setKind(event.target.value as BlacklistKind)}
          disabled={busy || confirming}
        >
          {KINDS.map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </select>
      </label>
      <p className="tf-field-hint">{VALUE_HINTS[kind]}</p>

      <label className="tf-field">
        <span>Value</span>
        <input
          className="tf-input"
          value={value}
          maxLength={120}
          onChange={(event) => setValue(event.target.value)}
          placeholder={VALUE_HINTS[kind]}
          disabled={busy || confirming}
        />
      </label>

      <label className="tf-field">
        <span>Reason (required)</span>
        <textarea
          className="tf-textarea"
          maxLength={REASON_MAX}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          placeholder="A specific reason, for example a chargeback reference."
          rows={3}
          disabled={busy || confirming}
        />
      </label>
      <div className="tf-field-hint">
        {reason.trim().length}/{REASON_MAX} characters
      </div>

      <label className="tf-field">
        <span>Evidence (optional)</span>
        <textarea
          className="tf-textarea"
          maxLength={EVIDENCE_MAX}
          value={evidence}
          onChange={(event) => setEvidence(event.target.value)}
          rows={3}
          disabled={busy || confirming}
        />
      </label>
      <div className="tf-field-hint">
        {evidence.length}/{EVIDENCE_MAX} characters
      </div>

      {confirming ? (
        <div className="tf-confirm" role="group" aria-label="Confirm blacklist entry">
          <p>
            Anyone matching this can't sign up, sign in, pass KYC or be a guarantor, and signed-in users are
            signed out within 15 minutes.
          </p>
          <div className="tf-decision-buttons">
            <button className="tf-button tf-button-danger tf-button-inline" type="button" disabled={busy} onClick={() => void save()}>
              {busy ? 'Saving…' : 'Confirm add'}
            </button>
            <button
              className="tf-button tf-button-secondary tf-button-inline"
              type="button"
              disabled={busy}
              onClick={() => setConfirming(false)}
            >
              Back
            </button>
          </div>
        </div>
      ) : (
        <div className="tf-decision-buttons">
          <button
            className="tf-button tf-button-inline"
            type="button"
            disabled={!canSubmit || busy}
            onClick={() => {
              setError(null);
              setConfirming(true);
            }}
          >
            Review and add
          </button>
        </div>
      )}

      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
    </aside>
  );
}

function EntryPanel({
  entry,
  onClose,
  onSaved,
}: {
  entry: BlacklistEntry;
  onClose: () => void;
  onSaved: (message: string) => void;
}) {
  const [reason, setReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const remove = async () => {
    const trimmed = reason.trim();
    if (trimmed.length === 0) {
      setError('A removal needs a reason.');
      return;
    }

    setBusy(true);
    setError(null);
    try {
      await removeBlacklistEntry(entry.id, { reason: trimmed });
      onSaved(`${entry.value} was removed from the blacklist.`);
    } catch (err) {
      setError(errorText(err, 'The entry could not be removed.'));
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="Blacklist entry">
      <div className="tf-section-head">
        <h3>Blacklist entry</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{entry.kind}</h4>
        {entry.removedAtUtc ? (
          <span className="tf-chip tf-chip-rejected">Removed</span>
        ) : (
          <span className="tf-chip tf-chip-verified">Active</span>
        )}
      </div>

      <dl className="tf-detail-list">
        <dt>Value</dt>
        <dd className="tf-mono">{entry.value}</dd>
        <dt>Reason</dt>
        <dd>{entry.reason}</dd>
        <dt>Added by</dt>
        <dd className="tf-mono">{entry.createdBy}</dd>
        <dt>Added</dt>
        <dd>{formatDate(entry.createdAtUtc)}</dd>
        {entry.removedAtUtc && (
          <>
            <dt>Removed by</dt>
            <dd className="tf-mono">{entry.removedBy ?? '—'}</dd>
            <dt>Removed</dt>
            <dd>{formatDate(entry.removedAtUtc)}</dd>
            <dt>Removal reason</dt>
            <dd>{entry.removalReason ?? '—'}</dd>
          </>
        )}
      </dl>

      <h5 className="tf-panel-heading">Evidence</h5>
      {entry.evidence ? (
        <p className="tf-evidence">{entry.evidence}</p>
      ) : (
        <p className="tf-muted">No evidence recorded.</p>
      )}

      {!entry.removedAtUtc && (
        <div className="tf-decision">
          {confirming ? (
            <div className="tf-confirm" role="group" aria-label="Confirm blacklist removal">
              <p>
                Remove <strong>{entry.value}</strong> from the blacklist? It stays in the list with who lifted
                it and why.
              </p>
              <div className="tf-decision-buttons">
                <button
                  className="tf-button tf-button-danger tf-button-inline"
                  type="button"
                  disabled={busy || reason.trim().length === 0}
                  onClick={() => void remove()}
                >
                  {busy ? 'Removing…' : 'Confirm remove'}
                </button>
                <button
                  className="tf-button tf-button-secondary tf-button-inline"
                  type="button"
                  disabled={busy}
                  onClick={() => setConfirming(false)}
                >
                  Cancel
                </button>
              </div>
            </div>
          ) : (
            <>
              <label className="tf-field">
                <span>Removal reason (required)</span>
                <textarea
                  className="tf-textarea"
                  maxLength={REASON_MAX}
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                  placeholder="Why this entry is being lifted."
                  rows={3}
                />
              </label>
              <div className="tf-field-hint">
                {reason.trim().length}/{REASON_MAX} characters
              </div>
              <div className="tf-decision-buttons">
                <button
                  className="tf-button tf-button-danger tf-button-inline"
                  type="button"
                  disabled={busy || reason.trim().length === 0}
                  onClick={() => {
                    setError(null);
                    setConfirming(true);
                  }}
                >
                  Remove
                </button>
              </div>
            </>
          )}

          {error && (
            <p className="tf-form-error" role="alert">
              {error}
            </p>
          )}
        </div>
      )}
    </aside>
  );
}
