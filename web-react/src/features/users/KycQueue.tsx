import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchKycQueue,
  fetchTailorForReview,
  rejectTailor,
  verifyTailor,
  type PagedResponse,
  type TailorProfile,
  type TailorReviewSummary,
} from '../../shared/api/client';
import { notifyKycChanged } from '../../shared/events';

const STATUSES = ['Pending', 'Verified', 'Rejected', 'Draft'];
const PAGE_SIZE = 20;
/** TailorProfile.MaxRejectionReasonLength on the API. */
const REJECTION_MAX = 500;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function KycQueue() {
  const [status, setStatus] = useState('Pending');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<TailorReviewSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(await fetchKycQueue({ status, page, pageSize: PAGE_SIZE }));
    } catch (err) {
      setError(errorText(err, 'Could not load the KYC queue.'));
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
    // Keeps the Overview pending count in step without a manual reload.
    notifyKycChanged();
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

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
              Oldest submission first. Links are fetched each time a review opens.
            </span>
            <span className="tf-pill tf-toolbar-count">{total} profiles</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading the KYC queue…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No {status.toLowerCase()} profiles right now.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Business</th>
                    <th>City</th>
                    <th>Status</th>
                    <th>Documents</th>
                    <th>Submitted</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr
                      key={item.tailorId}
                      className={item.tailorId === selectedId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => setSelectedId(item.tailorId)}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setSelectedId(item.tailorId);
                        }
                      }}
                    >
                      <td>{item.businessName}</td>
                      <td>
                        {item.city}, {item.countryCode}
                      </td>
                      <td>
                        <StatusChip status={item.status} />
                      </td>
                      <td>{item.kycDocumentCount}</td>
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
          tailorId={selectedId}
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
  tailorId,
  onClose,
  onDecided,
}: {
  tailorId: string;
  onClose: () => void;
  onDecided: (message: string) => void;
}) {
  const [profile, setProfile] = useState<TailorProfile | null>(null);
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
      setProfile(await fetchTailorForReview(tailorId));
    } catch (err) {
      setError(errorText(err, 'Could not load this review.'));
    } finally {
      setLoading(false);
    }
  }, [tailorId]);

  useEffect(() => {
    // Always a fresh request: KYC and photo links are short-lived and must never come from a cache.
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
        const updated = await verifyTailor(tailorId);
        onDecided(`${updated.businessName} is verified and visible to customers.`);
      } else {
        const updated = await rejectTailor(tailorId, trimmed);
        onDecided(`${updated.businessName} was rejected and the tailor was told why.`);
      }
    } catch (err) {
      setDecisionError(errorText(err, 'The decision could not be saved.'));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel" aria-label="KYC review">
      <div className="tf-section-head">
        <h3>KYC review</h3>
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
          <p>Loading documents and links…</p>
        </div>
      ) : error || !profile ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'This review could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <>
          <div className="tf-detail-title">
            <h4>{profile.businessName}</h4>
            <StatusChip status={profile.status} />
          </div>

          <dl className="tf-detail-list">
            <dt>Price band</dt>
            <dd>{profile.priceBand}</dd>
            <dt>Lead time</dt>
            <dd>{profile.leadTimeDays} days</dd>
            <dt>Submitted</dt>
            <dd>{formatDate(profile.submittedAtUtc)}</dd>
            {profile.bio && (
              <>
                <dt>Bio</dt>
                <dd>{profile.bio}</dd>
              </>
            )}
          </dl>

          <h5 className="tf-panel-heading">Address</h5>
          <p className="tf-panel-text">
            {profile.address.line}
            <br />
            {profile.address.city}
            {profile.address.region ? `, ${profile.address.region}` : ''} · {profile.address.countryCode}
            {profile.address.postalCode ? ` · ${profile.address.postalCode}` : ''}
          </p>

          <h5 className="tf-panel-heading">Social handles</h5>
          <SocialHandlesList profile={profile} />

          <h5 className="tf-panel-heading">Photos</h5>
          {profile.photos.length === 0 ? (
            <p className="tf-muted">No photos uploaded.</p>
          ) : (
            <div className="tf-photo-grid">
              {profile.photos.map((photo) =>
                photo.url ? (
                  <a key={photo.photoId} href={photo.url} target="_blank" rel="noreferrer">
                    <img src={photo.url} alt={`${profile.businessName} work sample`} />
                  </a>
                ) : (
                  <span key={photo.photoId} className="tf-photo-missing">
                    Link unavailable
                  </span>
                )
              )}
            </div>
          )}

          <h5 className="tf-panel-heading">KYC documents</h5>
          {profile.kycDocuments.length === 0 ? (
            <p className="tf-muted">No documents uploaded.</p>
          ) : (
            <ul className="tf-doc-list">
              {profile.kycDocuments.map((document) => (
                <li key={document.documentId}>
                  <div>
                    <strong>{document.type}</strong>
                    <span className="tf-muted"> · {formatDate(document.uploadedAtUtc)}</span>
                  </div>
                  {document.downloadUrl ? (
                    <a href={document.downloadUrl} target="_blank" rel="noreferrer">
                      Open document
                    </a>
                  ) : (
                    <span className="tf-muted">Link unavailable</span>
                  )}
                </li>
              ))}
            </ul>
          )}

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
                <div className="tf-confirm" role="group" aria-label="Confirm verification">
                  <p>
                    Verify <strong>{profile.businessName}</strong>? Their profile becomes visible to customers.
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
                <div className="tf-confirm" role="group" aria-label="Confirm rejection">
                  <label className="tf-field">
                    <span>Rejection reason (required)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Tell the tailor exactly what to fix."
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
          ) : (
            <p className="tf-notice">
              {profile.status === 'Rejected' && profile.rejectionReason
                ? `Rejected: ${profile.rejectionReason}`
                : `This profile is ${profile.status.toLowerCase()}; only Pending profiles can be decided.`}
            </p>
          )}
        </>
      )}
    </aside>
  );
}

function SocialHandlesList({ profile }: { profile: TailorProfile }) {
  const handles = profile.socialHandles;
  const entries = [
    ['Instagram', handles.instagram],
    ['TikTok', handles.tikTok],
    ['Facebook', handles.facebook],
    ['X', handles.x],
    ['Website', handles.website],
  ].filter((entry): entry is [string, string] => Boolean(entry[1]));

  if (entries.length === 0) return <p className="tf-muted">None provided.</p>;

  return (
    <ul className="tf-plain-list">
      {entries.map(([label, value]) => (
        <li key={label}>
          <strong>{label}:</strong> {value}
        </li>
      ))}
    </ul>
  );
}
