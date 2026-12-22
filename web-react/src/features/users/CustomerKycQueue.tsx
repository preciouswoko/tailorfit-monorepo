import { useCallback, useEffect, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import { type PagedResponse } from '../../shared/api/client';
import {
  fetchCustomerKycForReview,
  fetchCustomerKycQueue,
  rejectCustomerKyc,
  verifyCustomerKyc,
  type AdminCustomerKyc,
  type AdminCustomerKycSummary,
} from '../../shared/api/kyc';
import { notifyKycChanged } from '../../shared/events';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { KycConfirmationAttachments } from './KycConfirmationAttachments';

const CUSTOMER_KYC_COLUMNS: CsvColumn<AdminCustomerKycSummary>[] = [
  { header: 'KYC ID', value: (c) => c.kycId },
  { header: 'User ID', value: (c) => c.userId },
  { header: 'Email', value: (c) => c.userEmail ?? '' },
  { header: 'Phone', value: (c) => c.userPhone ?? '' },
  { header: 'ID Type', value: (c) => c.idType },
  { header: 'Status', value: (c) => c.status },
  { header: 'Documents', value: (c) => c.documentCount },
  { header: 'Submitted (UTC)', value: (c) => c.submittedAtUtc ?? '' },
];

const STATUSES = ['Pending', 'Verified', 'Rejected', 'Draft'];
const PAGE_SIZE = 20;
const REJECTION_MAX = 500;
const NOTES_MAX = 2000;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function CustomerKycQueue() {
  const [status, setStatus] = useState('Pending');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminCustomerKycSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(await fetchCustomerKycQueue({ status, page, pageSize: PAGE_SIZE }));
    } catch (err) {
      setError(errorText(err, 'Could not load the customer KYC queue.'));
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
    setSelectedId(null);
    void load();
    notifyKycChanged();
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () => fetchAllPages((p, ps) => fetchCustomerKycQueue({ status, page: p, pageSize: ps })),
    [status]
  );

  return (
    <div className={`tf-split${selectedId ? ' has-panel' : ''}`}>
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
              Oldest submission first. Document links expire after 10 minutes.
            </span>
            <ExportButtons
              filename={`tailorfit-customer-kyc-${status.toLowerCase()}`}
              columns={CUSTOMER_KYC_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
            <span className="tf-pill tf-toolbar-count">{total} customers</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the customer KYC queue…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No {status.toLowerCase()} customer submissions right now.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Customer</th>
                    <th>ID type</th>
                    <th>Status</th>
                    <th>Documents</th>
                    <th>Submitted</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr
                      key={item.kycId}
                      className={item.kycId === selectedId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setSelectedId(item.kycId)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setSelectedId(item.kycId);
                        }
                      }}
                    >
                      <td>
                        {item.userEmail || item.userId}
                        {item.userPhone && <div className="tf-muted">{item.userPhone}</div>}
                      </td>
                      <td>{item.idType}</td>
                      <td>
                        <StatusChip status={item.status} />
                      </td>
                      <td>{item.documentCount}</td>
                      <td>{formatDate(item.submittedAtUtc)}</td>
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
        <CustomerReviewPanel
          key={selectedId}
          kycId={selectedId}
          onClose={() => setSelectedId(null)}
          onDecided={handleDecided}
        />
      )}
    </div>
  );
}

function StatusChip({ status }: { status: string }) {
  return <span className={`tf-chip tf-chip-${status.toLowerCase()}`}>{status}</span>;
}

function CustomerReviewPanel({
  kycId,
  onClose,
  onDecided,
}: {
  kycId: string;
  onClose: () => void;
  onDecided: (message: string) => void;
}) {
  const [record, setRecord] = useState<AdminCustomerKyc | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [decision, setDecision] = useState<'verify' | 'reject' | null>(null);
  const [reason, setReason] = useState('');
  const [notes, setNotes] = useState('');
  const [busy, setBusy] = useState(false);
  const [decisionError, setDecisionError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setRecord(await fetchCustomerKycForReview(kycId));
    } catch (err) {
      setError(errorText(err, 'Could not load this customer KYC review.'));
    } finally {
      setLoading(false);
    }
  }, [kycId]);

  useEffect(() => {
    void load();
  }, [load]);

  const decide = async () => {
    if (!decision || !record) return;
    const trimmedReason = reason.trim();
    const trimmedNotes = notes.trim();
    if (decision === 'reject' && trimmedReason.length === 0) {
      setDecisionError('A reason is required.');
      return;
    }

    setBusy(true);
    setDecisionError(null);
    try {
      if (decision === 'verify') {
        const updated = await verifyCustomerKyc(kycId, trimmedNotes || null);
        onDecided(`${updated.userEmail || updated.userId} is now KYC verified.`);
      } else {
        const wasVerified = record.status === 'Verified';
        const updated = await rejectCustomerKyc(kycId, trimmedReason, trimmedNotes || null);
        onDecided(
          wasVerified
            ? `Revoked verification for ${updated.userEmail || updated.userId}.`
            : `${updated.userEmail || updated.userId} was rejected and notified.`,
        );
      }
    } catch (err) {
      setDecisionError(errorText(err, 'The decision could not be saved.'));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="Customer KYC review">
      <div className="tf-section-head">
        <h3>Customer KYC review</h3>
        <div className="tf-panel-head-actions">
          <button className="tf-link-button" type="button" onClick={() => void load()} disabled={busy}>
            Reload links
          </button>
          <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
            Close
          </button>
        </div>
      </div>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={36} />
          <p>Loading customer ID documents…</p>
        </div>
      ) : error || !record ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'This review could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <>
          <div className="tf-detail-title">
            <h4>{record.userEmail || record.userId}</h4>
            <StatusChip status={record.status} />
          </div>

          <dl className="tf-detail-list">
            <dt>User ID</dt>
            <dd className="tf-mono">{record.userId}</dd>
            <dt>Phone</dt>
            <dd>{record.userPhone ?? '—'}</dd>
            <dt>ID type</dt>
            <dd>{record.idType}</dd>
            <dt>ID number</dt>
            <dd className="tf-mono">{record.idNumber}</dd>
            <dt>Submitted</dt>
            <dd>{formatDate(record.submittedAtUtc)}</dd>
            <dt>Reviewed</dt>
            <dd>{formatDate(record.reviewedAtUtc)}</dd>
            {record.reviewNotes && (
              <>
                <dt>Review notes</dt>
                <dd>{record.reviewNotes}</dd>
              </>
            )}
          </dl>

          <h5 className="tf-panel-heading">Submitted ID documents</h5>
          {record.documents.length === 0 ? (
            <p className="tf-muted">No documents uploaded.</p>
          ) : (
            <ul className="tf-doc-list">
              {record.documents.map((doc) => (
                <li key={doc.documentId}>
                  <div>
                    <strong>{doc.type}</strong>
                    <span className="tf-muted"> · {formatDate(doc.uploadedAtUtc)}</span>
                  </div>
                  {doc.downloadUrl ? (
                    <a href={doc.downloadUrl} target="_blank" rel="noreferrer">
                      Open document
                    </a>
                  ) : (
                    <span className="tf-muted">Link unavailable</span>
                  )}
                </li>
              ))}
            </ul>
          )}

          <KycConfirmationAttachments subjectType="Customer" subjectId={record.kycId} disabled={busy} />

          {record.status === 'Pending' ? (
            <div className="tf-decision">
              <label className="tf-field">
                <span>Admin review notes (optional, admin only)</span>
                <textarea
                  className="tf-textarea"
                  maxLength={NOTES_MAX}
                  value={notes}
                  onChange={(event) => setNotes(event.target.value)}
                  placeholder="Optional check notes for audit."
                  rows={2}
                  disabled={busy}
                />
              </label>

              {decision === null && (
                <div className="tf-decision-buttons">
                  <button
                    className="tf-button tf-button-inline"
                    type="button"
                    onClick={() => {
                      setDecision('verify');
                      setDecisionError(null);
                    }}
                  >
                    Approve &amp; Verify
                  </button>
                  <button
                    className="tf-button tf-button-danger tf-button-inline"
                    type="button"
                    onClick={() => {
                      setDecision('reject');
                      setDecisionError(null);
                    }}
                  >
                    Reject
                  </button>
                </div>
              )}

              {decision === 'verify' && (
                <div className="tf-confirm" role="group" aria-label="Confirm customer verification">
                  <p>
                    Approve KYC for <strong>{record.userEmail || record.userId}</strong>? Their due
                    diligence status will move to Verified.
                  </p>
                  <div className="tf-decision-buttons">
                    <button
                      className="tf-button tf-button-inline"
                      type="button"
                      disabled={busy}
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
                <div className="tf-confirm" role="group" aria-label="Confirm customer rejection">
                  <label className="tf-field">
                    <span>Rejection reason (required)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Tell the customer what to fix."
                      rows={3}
                    />
                  </label>
                  <div className="tf-field-hint">
                    {reason.trim().length}/{REJECTION_MAX} characters
                  </div>
                  <div className="tf-decision-buttons">
                    <button
                      className="tf-button tf-button-danger tf-button-inline"
                      type="button"
                      disabled={busy}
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
                        setDecisionError(null);
                      }}
                    >
                      Cancel
                    </button>
                  </div>
                </div>
              )}

              {decisionError && (
                <p className="tf-form-error" role="alert">
                  {decisionError}
                </p>
              )}
            </div>
          ) : record.status === 'Verified' ? (
            <div className="tf-decision">
              {decision !== 'reject' ? (
                <div className="tf-decision-buttons">
                  <button
                    className="tf-button tf-button-danger tf-button-inline"
                    type="button"
                    onClick={() => {
                      setDecision('reject');
                      setDecisionError(null);
                    }}
                  >
                    Revoke verification
                  </button>
                </div>
              ) : (
                <div className="tf-confirm" role="group" aria-label="Confirm revoke verification">
                  <p>
                    Revoke KYC verification for <strong>{record.userEmail || record.userId}</strong>?
                    They will be notified and asked to resubmit.
                  </p>
                  <label className="tf-field">
                    <span>Reason (required, shown to customer)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Why is verification being revoked?"
                      rows={3}
                    />
                  </label>
                  <div className="tf-field-hint">
                    {reason.trim().length}/{REJECTION_MAX} characters
                  </div>
                  <label className="tf-field">
                    <span>Admin notes (optional)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={NOTES_MAX}
                      value={notes}
                      onChange={(event) => setNotes(event.target.value)}
                      rows={2}
                    />
                  </label>
                  <div className="tf-decision-buttons">
                    <button
                      className="tf-button tf-button-danger tf-button-inline"
                      type="button"
                      disabled={busy}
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
                        setDecisionError(null);
                      }}
                    >
                      Cancel
                    </button>
                  </div>
                </div>
              )}

              {decisionError && (
                <p className="tf-form-error" role="alert">
                  {decisionError}
                </p>
              )}
            </div>
          ) : (
            <p className="tf-notice">
              {record.status === 'Rejected' && record.rejectionReason
                ? `Rejected: ${record.rejectionReason}`
                : `This submission is ${record.status.toLowerCase()}.`}
            </p>
          )}
        </>
      )}
    </aside>
  );
}
