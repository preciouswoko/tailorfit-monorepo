import { useCallback, useEffect, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchRiderForReview,
  fetchRiderKycQueue,
  rejectRider,
  verifyRider,
  type PagedResponse,
  type RiderProfile,
  type RiderReviewSummary,
} from '../../shared/api/client';
import { notifyKycChanged } from '../../shared/events';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { KycConfirmationAttachments } from './KycConfirmationAttachments';

const RIDER_KYC_COLUMNS: CsvColumn<RiderReviewSummary>[] = [
  { header: 'Rider ID', value: (r) => r.riderId },
  { header: 'Plate Number', value: (r) => r.plateNumber },
  { header: 'Vehicle Type', value: (r) => r.vehicleType },
  { header: 'City', value: (r) => r.city },
  { header: 'Country', value: (r) => r.countryCode },
  { header: 'Status', value: (r) => r.status },
  { header: 'Documents', value: (r) => r.documentCount },
  { header: 'Submitted (UTC)', value: (r) => r.submittedAtUtc ?? '' },
];

const STATUSES = ['Pending', 'Verified', 'Rejected', 'Draft'];
const PAGE_SIZE = 20;
/** RiderProfile.MaxRejectionReasonLength on the API. */
const REJECTION_MAX = 500;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function RiderKycQueue() {
  const [status, setStatus] = useState('Pending');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<RiderReviewSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(await fetchRiderKycQueue({ status, page, pageSize: PAGE_SIZE }));
    } catch (err) {
      setError(errorText(err, 'Could not load the rider KYC queue.'));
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
    () => fetchAllPages((p, ps) => fetchRiderKycQueue({ status, page: p, pageSize: ps })),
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
              Oldest submission first. Licence and vehicle links are fetched each time a review opens.
            </span>
            <ExportButtons
              filename={`tailorfit-rider-kyc-${status.toLowerCase()}`}
              columns={RIDER_KYC_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
            <span className="tf-pill tf-toolbar-count">{total} riders</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the rider KYC queue…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No {status.toLowerCase()} riders right now.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Plate</th>
                    <th>Vehicle</th>
                    <th>Zone</th>
                    <th>Status</th>
                    <th>Documents</th>
                    <th>Submitted</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr
                      key={item.riderId}
                      className={item.riderId === selectedId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setSelectedId(item.riderId)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setSelectedId(item.riderId);
                        }
                      }}
                    >
                      <td>{item.plateNumber}</td>
                      <td>{item.vehicleType}</td>
                      <td>
                        {item.city}, {item.countryCode}
                      </td>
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
        <ReviewPanel
          key={selectedId}
          riderId={selectedId}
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

function ReviewPanel({
  riderId,
  onClose,
  onDecided,
}: {
  riderId: string;
  onClose: () => void;
  onDecided: (message: string) => void;
}) {
  const [profile, setProfile] = useState<RiderProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [decision, setDecision] = useState<'verify' | 'reject' | null>(null);
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [decisionError, setDecisionError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setProfile(await fetchRiderForReview(riderId));
    } catch (err) {
      setError(errorText(err, 'Could not load this rider review.'));
    } finally {
      setLoading(false);
    }
  }, [riderId]);

  useEffect(() => {
    void load();
  }, [load]);

  const decide = async () => {
    if (!decision) return;
    const trimmed = reason.trim();
    if (decision === 'reject' && trimmed.length === 0) {
      setDecisionError('A rejection needs a reason.');
      return;
    }

    setBusy(true);
    setDecisionError(null);
    try {
      if (decision === 'verify') {
        const updated = await verifyRider(riderId);
        onDecided(`${updated.plateNumber} is verified and may go online.`);
      } else {
        const wasVerified = profile?.status === 'Verified';
        const updated = await rejectRider(riderId, trimmed);
        onDecided(
          wasVerified
            ? `Revoked verification for ${updated.plateNumber}. The rider has been taken offline.`
            : `${updated.plateNumber} was rejected and the rider was told why.`,
        );
      }
    } catch (err) {
      setDecisionError(errorText(err, 'The decision could not be saved.'));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="Rider KYC review">
      <div className="tf-section-head">
        <h3>Rider KYC review</h3>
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
          <p>Loading licence and vehicle photos…</p>
        </div>
      ) : error || !profile ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'This rider review could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <>
          <div className="tf-detail-title">
            <h4>{profile.plateNumber}</h4>
            <StatusChip status={profile.status} />
          </div>

          <dl className="tf-detail-list">
            <dt>Vehicle</dt>
            <dd>{profile.vehicleType}</dd>
            <dt>Licence</dt>
            <dd>{profile.licenceNumber}</dd>
            <dt>Licence expiry</dt>
            <dd>{profile.licenceExpiry}</dd>
            <dt>Operating zone</dt>
            <dd>
              {profile.city}, {profile.countryCode}
            </dd>
            <dt>Online</dt>
            <dd>{profile.isOnline ? 'Yes' : 'No'}</dd>
            <dt>Submitted</dt>
            <dd>{formatDate(profile.submittedAtUtc)}</dd>
          </dl>

          <h5 className="tf-panel-heading">Licence and vehicle photos</h5>
          {profile.documents.length === 0 ? (
            <p className="tf-muted">No documents uploaded.</p>
          ) : (
            <ul className="tf-doc-list">
              {profile.documents.map((document) => (
                <li key={document.documentId}>
                  <div>
                    <strong>{document.type}</strong>
                    <span className="tf-muted"> · {formatDate(document.uploadedAtUtc)}</span>
                  </div>
                  {document.downloadUrl ? (
                    <a href={document.downloadUrl} target="_blank" rel="noreferrer">
                      Open photo
                    </a>
                  ) : (
                    <span className="tf-muted">Link unavailable</span>
                  )}
                </li>
              ))}
            </ul>
          )}

          <KycConfirmationAttachments subjectType="Rider" subjectId={riderId} disabled={busy} />

          {profile.status === 'Pending' ? (
            <div className="tf-decision">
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
                    Verify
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
                <div className="tf-confirm" role="group" aria-label="Confirm rider verification">
                  <p>
                    Verify <strong>{profile.plateNumber}</strong>? The rider may go online once due diligence passes.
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
                <div className="tf-confirm" role="group" aria-label="Confirm rider rejection">
                  <label className="tf-field">
                    <span>Rejection reason (required)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Tell the rider exactly what to fix."
                      rows={4}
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
          ) : profile.status === 'Verified' ? (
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
                <div className="tf-confirm" role="group" aria-label="Confirm revoke rider verification">
                  <p>
                    Revoke verification for <strong>{profile.plateNumber}</strong>? The rider will be
                    taken offline immediately and cannot accept trips until re-verified.
                  </p>
                  <label className="tf-field">
                    <span>Reason (required, shown to rider)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Tell the rider why verification is being revoked."
                      rows={4}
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
              {profile.status === 'Rejected' && profile.rejectionReason
                ? `Rejected: ${profile.rejectionReason}`
                : `This rider is ${profile.status.toLowerCase()}.`}
            </p>
          )}
        </>
      )}
    </aside>
  );
}
