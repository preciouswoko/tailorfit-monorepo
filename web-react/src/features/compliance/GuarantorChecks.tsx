import { useCallback, useEffect, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { LevelBadge } from '../../components/LevelBadge';
import { RingTLoader } from '../../components/RingTLoader';
import {
  ApiError,
  fetchGuarantorQueue,
  fetchUserDueDiligence,
  rejectGuarantor,
  verifyGuarantor,
  type AdminGuarantor,
  type DueDiligenceStatus,
  type PagedResponse,
} from '../../shared/api/client';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { KycConfirmationAttachments } from '../users/KycConfirmationAttachments';

const GUARANTOR_COLUMNS: CsvColumn<AdminGuarantor>[] = [
  { header: 'Guarantor ID', value: (g) => g.id },
  { header: 'Guarantor Name', value: (g) => g.fullName },
  { header: 'Guarantor Phone', value: (g) => g.phoneNumber },
  { header: 'Guarantor Email', value: (g) => g.email ?? '' },
  { header: 'Address', value: (g) => g.address },
  { header: 'Occupation', value: (g) => g.occupation },
  { header: 'Relationship', value: (g) => g.relationship },
  { header: 'ID Type', value: (g) => g.idType },
  { header: 'ID Number (last 4)', value: (g) => g.idNumber },
  { header: 'User Email', value: (g) => g.userEmail },
  { header: 'User Role', value: (g) => g.userRole },
  { header: 'Status', value: (g) => g.status },
  { header: 'Submitted (UTC)', value: (g) => g.createdAtUtc },
  { header: 'Decided (UTC)', value: (g) => g.decidedAtUtc ?? '' },
  { header: 'Rejection Reason', value: (g) => g.rejectionReason ?? '' },
];

/** Export files leave the portal, so they carry only the last 4 characters. The full number stays in the check panel. */
function withMaskedId(guarantor: AdminGuarantor): AdminGuarantor {
  const { idNumber } = guarantor;
  return { ...guarantor, idNumber: idNumber.length > 4 ? `****${idNumber.slice(-4)}` : '****' };
}

const STATUSES = ['Pending', 'Verified', 'Rejected'];
const PAGE_SIZE = 20;
/** Guarantor.MaxNotesLength on the API. */
const NOTES_MAX = 2000;
/** Guarantor.MaxReasonLength on the API. */
const REASON_MAX = 500;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function GuarantorChecks() {
  const [status, setStatus] = useState('Pending');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminGuarantor> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<AdminGuarantor | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(await fetchGuarantorQueue({ status, page, pageSize: PAGE_SIZE }));
    } catch (err) {
      setError(errorText(err, 'Could not load the guarantor queue.'));
    } finally {
      setLoading(false);
    }
  }, [status, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const changeStatus = (next: string) => {
    setStatus(next);
    setPage(1);
  };

  const handleDecided = (message: string) => {
    setNotice(message);
    setSelected(null);
    void load();
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    async () => {
      const guarantors = await fetchAllPages((p, ps) => fetchGuarantorQueue({ status, page: p, pageSize: ps }));
      return guarantors.map(withMaskedId);
    },
    [status]
  );

  return (
    <div className={`tf-split${selected ? ' has-panel' : ''}`}>
      <div>
        <div className="tf-card">
          <div className="tf-toolbar">
            <label className="tf-field tf-field-inline">
              <span>Status</span>
              <select
                className="tf-select"
                value={status}
                onChange={(event) => changeStatus(event.target.value)}
              >
                {STATUSES.map((option) => (
                  <option key={option} value={option}>
                    {option}
                  </option>
                ))}
              </select>
            </label>
            <span className="tf-muted tf-toolbar-note">
              Oldest submission first. Open a row to see the user's full due diligence picture.
            </span>
            <ExportButtons
              filename={`tailorfit-guarantors-${status.toLowerCase()}`}
              columns={GUARANTOR_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
            <span className="tf-pill tf-toolbar-count">{total} guarantors</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the guarantor queue…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No {status.toLowerCase()} guarantors right now.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Guarantor</th>
                    <th>User</th>
                    <th>Relationship</th>
                    <th>ID type</th>
                    <th>Submitted</th>
                    <th>Status</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr
                      key={item.id}
                      className={item.id === selected?.id ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setSelected(item)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setSelected(item);
                        }
                      }}
                    >
                      <td>{item.fullName}</td>
                      <td>
                        {item.userEmail}
                        <div className="tf-muted">{item.userRole}</div>
                      </td>
                      <td>{item.relationship}</td>
                      <td>{item.idType}</td>
                      <td>{formatDate(item.createdAtUtc)}</td>
                      <td>
                        <StatusChip status={item.status} />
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

      {selected && (
        <GuarantorPanel
          key={selected.id}
          guarantor={selected}
          onClose={() => setSelected(null)}
          onDecided={handleDecided}
        />
      )}
    </div>
  );
}

function StatusChip({ status }: { status: string }) {
  return <span className={`tf-chip tf-chip-${status.toLowerCase()}`}>{status}</span>;
}

function GuarantorPanel({
  guarantor,
  onClose,
  onDecided,
}: {
  guarantor: AdminGuarantor;
  onClose: () => void;
  onDecided: (message: string) => void;
}) {
  const [contactChecked, setContactChecked] = useState(false);
  const [idChecked, setIdChecked] = useState(false);
  const [addressChecked, setAddressChecked] = useState(false);
  const [notes, setNotes] = useState('');
  const [reason, setReason] = useState('');
  const [decision, setDecision] = useState<'verify' | 'reject' | null>(null);
  const [busy, setBusy] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const allChecked = contactChecked && idChecked && addressChecked;

  const decide = async () => {
    if (!decision) return;
    setBusy(true);
    setFormError(null);
    try {
      if (decision === 'verify') {
        await verifyGuarantor(guarantor.id, {
          contactChecked,
          idChecked,
          addressChecked,
          notes: notes.trim() || null,
        });
        onDecided(`${guarantor.fullName} passed the investigation.`);
      } else {
        const trimmed = reason.trim();
        if (trimmed.length === 0) {
          setFormError('A rejection needs a reason.');
          setBusy(false);
          return;
        }
        const wasVerified = guarantor.status === 'Verified';
        await rejectGuarantor(guarantor.id, {
          reason: trimmed,
          notes: notes.trim() || null,
        });
        onDecided(
          wasVerified
            ? `Revoked guarantor verification for ${guarantor.fullName}.`
            : `${guarantor.fullName} was rejected and the user was told why.`,
        );
      }
    } catch (err) {
      setFormError(decisionErrorText(err));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="Guarantor check">
      <div className="tf-section-head">
        <h3>Guarantor check</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{guarantor.fullName}</h4>
        <StatusChip status={guarantor.status} />
      </div>

      <dl className="tf-detail-list">
        <dt>User</dt>
        <dd>
          {guarantor.userEmail}
          <div className="tf-muted">{guarantor.userRole}</div>
        </dd>
        <dt>Phone</dt>
        <dd>{guarantor.phoneNumber}</dd>
        <dt>Email</dt>
        <dd>{guarantor.email ?? '—'}</dd>
        <dt>Address</dt>
        <dd>{guarantor.address}</dd>
        <dt>Occupation</dt>
        <dd>{guarantor.occupation}</dd>
        <dt>Relationship</dt>
        <dd>{guarantor.relationship}</dd>
        <dt>ID type</dt>
        <dd>{guarantor.idType}</dd>
        <dt>ID number</dt>
        <dd className="tf-mono">{guarantor.idNumber}</dd>
        <dt>Submitted</dt>
        <dd>{formatDate(guarantor.createdAtUtc)}</dd>
        <dt>Decided</dt>
        <dd>{formatDate(guarantor.decidedAtUtc)}</dd>
      </dl>

      <h5 className="tf-panel-heading">User's due diligence</h5>
      <DueDiligenceSummary userId={guarantor.userId} currentGuarantorId={guarantor.id} />

      <KycConfirmationAttachments subjectType="Guarantor" subjectId={guarantor.id} disabled={busy} />

      <h5 className="tf-panel-heading">Investigation</h5>
      {guarantor.status === 'Pending' ? (
        <div className="tf-decision">
          <label className="tf-check-row">
            <input
              type="checkbox"
              checked={contactChecked}
              onChange={(event) => setContactChecked(event.target.checked)}
              disabled={busy}
            />
            <span>Spoke to the guarantor on this phone and they confirmed</span>
          </label>
          <label className="tf-check-row">
            <input
              type="checkbox"
              checked={idChecked}
              onChange={(event) => setIdChecked(event.target.checked)}
              disabled={busy}
            />
            <span>ID matches the name and number</span>
          </label>
          <label className="tf-check-row">
            <input
              type="checkbox"
              checked={addressChecked}
              onChange={(event) => setAddressChecked(event.target.checked)}
              disabled={busy}
            />
            <span>Address confirmed</span>
          </label>

          <label className="tf-field">
            <span>Investigation notes (admin only)</span>
            <textarea
              className="tf-textarea"
              maxLength={NOTES_MAX}
              value={notes}
              onChange={(event) => setNotes(event.target.value)}
              placeholder="Who you spoke to, what you checked, anything the next reviewer needs."
              rows={3}
              disabled={busy}
            />
          </label>
          <div className="tf-field-hint">
            {notes.length}/{NOTES_MAX} characters
          </div>

          {decision === null && (
            <div className="tf-decision-buttons">
              <button
                className="tf-button tf-button-inline"
                type="button"
                disabled={!allChecked || busy}
                onClick={() => {
                  setDecision('verify');
                  setFormError(null);
                }}
              >
                Verify
              </button>
              <button
                className="tf-button tf-button-danger tf-button-inline"
                type="button"
                disabled={busy}
                onClick={() => {
                  setDecision('reject');
                  setFormError(null);
                }}
              >
                Reject
              </button>
            </div>
          )}

          {!allChecked && decision === null && (
            <p className="tf-field-hint">Tick all three checks to enable Verify.</p>
          )}

          {decision === 'verify' && (
            <div className="tf-confirm" role="group" aria-label="Confirm guarantor verification">
              <p>
                Verify <strong>{guarantor.fullName}</strong>? The user is told their guarantor passed.
              </p>
              <div className="tf-decision-buttons">
                <button
                  className="tf-button tf-button-inline"
                  type="button"
                  disabled={busy || !allChecked}
                  onClick={() => void decide()}
                >
                  {busy ? 'Saving…' : 'Confirm verify'}
                </button>
                <button
                  className="tf-button tf-button-secondary tf-button-inline"
                  type="button"
                  disabled={busy}
                  onClick={() => setDecision(null)}
                >
                  Cancel
                </button>
              </div>
            </div>
          )}

          {decision === 'reject' && (
            <div className="tf-confirm" role="group" aria-label="Confirm guarantor rejection">
              <label className="tf-field">
                <span>Reason (required, shown to the user)</span>
                <textarea
                  className="tf-textarea"
                  maxLength={REASON_MAX}
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                  placeholder="Tell the user exactly what could not be confirmed."
                  rows={3}
                  disabled={busy}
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
                  onClick={() => void decide()}
                >
                  {busy ? 'Saving…' : 'Confirm rejection'}
                </button>
                <button
                  className="tf-button tf-button-secondary tf-button-inline"
                  type="button"
                  disabled={busy}
                  onClick={() => {
                    setDecision(null);
                    setFormError(null);
                  }}
                >
                  Cancel
                </button>
              </div>
            </div>
          )}

          {formError && (
            <p className="tf-form-error" role="alert">
              {formError}
            </p>
          )}
        </div>
      ) : (
        <dl className="tf-detail-list">
          <dt>Contact checked</dt>
          <dd>{guarantor.investigation.contactChecked ? 'Yes' : 'No'}</dd>
          <dt>ID checked</dt>
          <dd>{guarantor.investigation.idChecked ? 'Yes' : 'No'}</dd>
          <dt>Address checked</dt>
          <dd>{guarantor.investigation.addressChecked ? 'Yes' : 'No'}</dd>
          <dt>Notes</dt>
          <dd>{guarantor.investigation.notes ?? '—'}</dd>
          <dt>Decided by</dt>
          <dd className="tf-mono">{guarantor.investigation.decidedBy ?? '—'}</dd>
          <dt>Decided</dt>
          <dd>{formatDate(guarantor.decidedAtUtc)}</dd>
          {guarantor.status === 'Rejected' && (
            <>
              <dt>Reason</dt>
              <dd>{guarantor.rejectionReason ?? '—'}</dd>
            </>
          )}
        </dl>
      )}

      {guarantor.status === 'Verified' && (
        <div className="tf-decision">
          {decision !== 'reject' ? (
            <div className="tf-decision-buttons">
              <button
                className="tf-button tf-button-danger tf-button-inline"
                type="button"
                disabled={busy}
                onClick={() => {
                  setDecision('reject');
                  setFormError(null);
                }}
              >
                Revoke verification
              </button>
            </div>
          ) : (
            <div className="tf-confirm" role="group" aria-label="Confirm revoke guarantor verification">
              <p>
                Revoke verification for <strong>{guarantor.fullName}</strong>? The user will be
                notified and asked to update or replace this guarantor.
              </p>
              <label className="tf-field">
                <span>Reason (required, shown to the user)</span>
                <textarea
                  className="tf-textarea"
                  maxLength={REASON_MAX}
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                  placeholder="Why is this guarantor's verification being revoked?"
                  rows={3}
                  disabled={busy}
                />
              </label>
              <div className="tf-field-hint">
                {reason.trim().length}/{REASON_MAX} characters
              </div>
              <label className="tf-field">
                <span>Investigation notes (optional, admin only)</span>
                <textarea
                  className="tf-textarea"
                  maxLength={NOTES_MAX}
                  value={notes}
                  onChange={(event) => setNotes(event.target.value)}
                  rows={2}
                  disabled={busy}
                />
              </label>
              <div className="tf-decision-buttons">
                <button
                  className="tf-button tf-button-danger tf-button-inline"
                  type="button"
                  disabled={busy || reason.trim().length === 0}
                  onClick={() => void decide()}
                >
                  {busy ? 'Saving…' : 'Confirm revoke'}
                </button>
                <button
                  className="tf-button tf-button-secondary tf-button-inline"
                  type="button"
                  disabled={busy}
                  onClick={() => {
                    setDecision(null);
                    setFormError(null);
                  }}
                >
                  Cancel
                </button>
              </div>
            </div>
          )}

          {formError && (
            <p className="tf-form-error" role="alert">
              {formError}
            </p>
          )}
        </div>
      )}
    </aside>
  );
}

function decisionErrorText(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 403)
      return `This guarantor can't be verified because their phone or ID number is blacklisted. ${error.message}`;
    if (error.status === 409) return `This guarantor was already decided: ${error.message}`;
    return error.message;
  }
  return error instanceof Error ? error.message : 'The decision could not be saved.';
}

function DueDiligenceSummary({ userId, currentGuarantorId }: { userId: string; currentGuarantorId: string }) {
  const [status, setStatus] = useState<DueDiligenceStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setStatus(await fetchUserDueDiligence(userId));
    } catch (err) {
      setError(errorText(err, 'Could not load this user’s due diligence.'));
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    void load();
  }, [load]);

  if (loading) {
    return (
      <div className="tf-inline-state" aria-live="polite">
        <RingTLoader size={32} />
        <p>Loading due diligence…</p>
      </div>
    );
  }

  if (error || !status) {
    return (
      <div className="tf-inline-state" role="alert">
        <p>{error ?? 'Due diligence could not be loaded.'}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
          Retry
        </button>
      </div>
    );
  }

  return (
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
                <strong>{guarantor.fullName}</strong>{' '}
                <StatusChip status={guarantor.status} />
                {guarantor.id === currentGuarantorId && <span className="tf-muted"> · this one</span>}
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
