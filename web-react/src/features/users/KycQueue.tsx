import { useCallback, useEffect, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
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
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import {
  createAdminTailorDesign,
  deleteAdminDesignVideo,
  deleteAdminTailorKyc,
  deleteAdminTailorPhoto,
  DESIGN_CATEGORIES,
  DESIGN_VIDEO_MAX_BYTES,
  fetchAdminTailorDesigns,
  KYC_DOCUMENT_TYPES,
  publishAdminTailorDesign,
  requestAdminDesignPhotoUpload,
  requestAdminDesignVideoUpload,
  requestAdminTailorKycUpload,
  requestAdminTailorPhotoUpload,
  uploadFileToPresignedUrl,
  type TailorDesignItem,
} from '../../shared/api/tailorUploads';
import { notifyKycChanged } from '../../shared/events';
import { KycConfirmationAttachments } from './KycConfirmationAttachments';

const STATUSES = ['Pending', 'Verified', 'Rejected', 'Draft'];
const PAGE_SIZE = 20;
const TAILOR_KYC_COLUMNS: CsvColumn<TailorReviewSummary>[] = [
  { header: 'Tailor ID', value: (t) => t.tailorId },
  { header: 'Business Name', value: (t) => t.businessName },
  { header: 'City', value: (t) => t.city },
  { header: 'Country', value: (t) => t.countryCode },
  { header: 'Status', value: (t) => t.status },
  { header: 'KYC Documents', value: (t) => t.kycDocumentCount },
  { header: 'Submitted (UTC)', value: (t) => t.submittedAtUtc ?? '' },
];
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

  const loadAllForExport = useCallback(
    () => fetchAllPages((p, ps) => fetchKycQueue({ status, page: p, pageSize: ps })),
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
              Oldest submission first. Links are fetched each time a review opens.
            </span>
            <ExportButtons
              filename={`tailorfit-tailor-kyc-${status.toLowerCase()}`}
              columns={TAILOR_KYC_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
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
        const wasVerified = profile?.status === 'Verified';
        const updated = await rejectTailor(tailorId, trimmed);
        onDecided(
          wasVerified
            ? `Revoked verification for ${updated.businessName}. Their profile is now hidden from customers.`
            : `${updated.businessName} was rejected and the tailor was told why.`,
        );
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
              {profile.photos.map((photo) => (
                <div key={photo.photoId} style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                  {photo.url ? (
                    <a href={photo.url} target="_blank" rel="noreferrer">
                      <img src={photo.url} alt={`${profile.businessName} work sample`} />
                    </a>
                  ) : (
                    <span className="tf-photo-missing">Link unavailable</span>
                  )}
                  <button
                    className="tf-link-button"
                    type="button"
                    disabled={busy}
                    onClick={async () => {
                      if (!window.confirm('Remove this studio photo?')) return;
                      try {
                        await deleteAdminTailorPhoto(tailorId, photo.photoId);
                        await load();
                      } catch (err) {
                        setError(errorText(err, 'Could not remove photo.'));
                      }
                    }}
                  >
                    Remove
                  </button>
                </div>
              ))}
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
                  <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
                    {document.downloadUrl ? (
                      <a href={document.downloadUrl} target="_blank" rel="noreferrer">
                        Open document
                      </a>
                    ) : (
                      <span className="tf-muted">Link unavailable</span>
                    )}
                    <button
                      className="tf-link-button"
                      type="button"
                      disabled={busy}
                      onClick={async () => {
                        if (!window.confirm(`Remove ${document.type} document?`)) return;
                        try {
                          await deleteAdminTailorKyc(tailorId, document.documentId);
                          await load();
                        } catch (err) {
                          setError(errorText(err, 'Could not remove document.'));
                        }
                      }}
                    >
                      Remove
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )}

          <KycConfirmationAttachments subjectType="Tailor" subjectId={tailorId} disabled={busy} />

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
                <div className="tf-confirm" role="group" aria-label="Confirm revoke tailor verification">
                  <p>
                    Revoke verification for <strong>{profile.businessName}</strong>? Their profile will
                    be hidden from customers until re-verified.
                  </p>
                  <label className="tf-field">
                    <span>Reason (required, shown to tailor)</span>
                    <textarea
                      className="tf-textarea"
                      maxLength={REJECTION_MAX}
                      value={reason}
                      onChange={(event) => setReason(event.target.value)}
                      placeholder="Tell the tailor why verification is being revoked."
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
                : `This profile is ${profile.status.toLowerCase()}.`}
            </p>
          )}

          <AdminTailorUploadSection tailorId={tailorId} onProfileChanged={() => void load()} />
        </>
      )}
    </aside>
  );
}

function AdminTailorUploadSection({
  tailorId,
  onProfileChanged,
}: {
  tailorId: string;
  onProfileChanged: () => void;
}) {
  const [tab, setTab] = useState<'photo' | 'kyc' | 'designs'>('photo');
  const [kycType, setKycType] = useState<string>(KYC_DOCUMENT_TYPES[0]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  // Designs state
  const [designs, setDesigns] = useState<TailorDesignItem[]>([]);
  const [designsLoading, setDesignsLoading] = useState(false);
  const [designTitle, setDesignTitle] = useState('');
  const [designCategory, setDesignCategory] = useState<string>(DESIGN_CATEGORIES[0]);
  const [designPriceNaira, setDesignPriceNaira] = useState('45000');
  const [designTurnaround, setDesignTurnaround] = useState('7');
  const [designDescription, setDesignDescription] = useState('');

  const loadDesigns = useCallback(async () => {
    setDesignsLoading(true);
    setError(null);
    try {
      const res = await fetchAdminTailorDesigns(tailorId, { page: 1, pageSize: 50 });
      setDesigns(res.items);
    } catch (err) {
      setError(errorText(err, 'Could not load tailor catalogue designs.'));
    } finally {
      setDesignsLoading(false);
    }
  }, [tailorId]);

  useEffect(() => {
    if (tab === 'designs') {
      void loadDesigns();
    }
  }, [tab, loadDesigns]);

  const handleUploadStudioPhoto = async (file: File | undefined) => {
    if (!file) return;
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const slot = await requestAdminTailorPhotoUpload(tailorId, file.type);
      await uploadFileToPresignedUrl(slot.uploadUrl, file);
      setNotice('Studio photo uploaded on behalf of this tailor (audit-logged).');
      onProfileChanged();
    } catch (err) {
      setError(errorText(err, 'Could not upload studio photo.'));
    } finally {
      setBusy(false);
    }
  };

  const handleUploadKyc = async (file: File | undefined) => {
    if (!file) return;
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const slot = await requestAdminTailorKycUpload(tailorId, kycType, file.type);
      await uploadFileToPresignedUrl(slot.uploadUrl, file);
      setNotice(`${kycType} document uploaded on behalf of this tailor (audit-logged).`);
      onProfileChanged();
    } catch (err) {
      setError(errorText(err, 'Could not upload KYC document.'));
    } finally {
      setBusy(false);
    }
  };

  const handleCreateDesign = async (event: React.FormEvent) => {
    event.preventDefault();
    const priceNaira = Number(designPriceNaira);
    const turnaroundDays = Number(designTurnaround);
    if (!designTitle.trim() || !Number.isFinite(priceNaira) || priceNaira <= 0) {
      setError('Enter a valid design title and price in Naira.');
      return;
    }
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      await createAdminTailorDesign(tailorId, {
        title: designTitle.trim(),
        description: designDescription.trim() || null,
        category: designCategory,
        priceMinor: Math.round(priceNaira * 100),
        turnaroundDays: Number.isFinite(turnaroundDays) && turnaroundDays > 0 ? turnaroundDays : 7,
        isAvailable: true,
      });
      setDesignTitle('');
      setDesignDescription('');
      setNotice('Draft design created. Upload a photo, then publish it.');
      await loadDesigns();
    } catch (err) {
      setError(errorText(err, 'Could not create draft design.'));
    } finally {
      setBusy(false);
    }
  };

  const handleDesignPhoto = async (designId: string, file: File | undefined) => {
    if (!file) return;
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const slot = await requestAdminDesignPhotoUpload(tailorId, designId, file.type);
      await uploadFileToPresignedUrl(slot.uploadUrl, file);
      setNotice('Design photo uploaded.');
      await loadDesigns();
    } catch (err) {
      setError(errorText(err, 'Could not upload design photo.'));
    } finally {
      setBusy(false);
    }
  };

  const resolveVideoContentType = (file: File): string => {
    const raw = (file.type || '').trim().toLowerCase();
    if (raw === 'video/mp4' || raw === 'video/quicktime' || raw === 'video/webm') {
      return raw;
    }
    const lower = file.name.toLowerCase();
    if (lower.endsWith('.mov')) return 'video/quicktime';
    if (lower.endsWith('.webm')) return 'video/webm';
    return 'video/mp4';
  };

  const handleDesignVideo = async (designId: string, file: File | undefined) => {
    if (!file) return;
    setError(null);
    setNotice(null);
    if (file.size > DESIGN_VIDEO_MAX_BYTES) {
      setError('Video is too large. Please keep showcase videos under 50 MB.');
      return;
    }
    setBusy(true);
    try {
      const contentType = resolveVideoContentType(file);
      const slot = await requestAdminDesignVideoUpload(tailorId, designId, contentType);
      try {
        await uploadFileToPresignedUrl(slot.uploadUrl, file, contentType);
      } catch (err) {
        // The design already points at the video that never arrived.
        await deleteAdminDesignVideo(tailorId, designId).catch(() => undefined);
        await loadDesigns();
        throw err;
      }
      setNotice('Design showcase video uploaded.');
      await loadDesigns();
    } catch (err) {
      setError(errorText(err, 'Could not upload design video. Use MP4, MOV, or WebM.'));
    } finally {
      setBusy(false);
    }
  };

  const handleRemoveDesignVideo = async (designId: string) => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      await deleteAdminDesignVideo(tailorId, designId);
      setNotice('Design video removed.');
      await loadDesigns();
    } catch (err) {
      setError(errorText(err, 'Could not remove design video.'));
    } finally {
      setBusy(false);
    }
  };

  const handlePublishDesign = async (designId: string) => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      await publishAdminTailorDesign(tailorId, designId);
      setNotice('Design published to the marketplace.');
      await loadDesigns();
    } catch (err) {
      setError(errorText(err, 'Could not publish design. Upload at least one photo first.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div style={{ marginTop: 20, paddingTop: 16, borderTop: '1px solid var(--tf-border)' }}>
      <h5 className="tf-panel-heading" style={{ marginTop: 0 }}>
        Upload on behalf of tailor
      </h5>
      <p className="tf-muted" style={{ fontSize: 13, marginBottom: 10 }}>
        Every admin upload is recorded in the audit log under <code>tailor.admin_upload</code>.
      </p>

      <div className="tf-tabs" role="tablist" aria-label="Admin tailor upload type" style={{ marginBottom: 12 }}>
        <button
          type="button"
          role="tab"
          aria-selected={tab === 'photo'}
          className={`tf-tab ${tab === 'photo' ? 'is-active' : ''}`}
          onClick={() => {
            setTab('photo');
            setError(null);
            setNotice(null);
          }}
        >
          Studio photo
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={tab === 'kyc'}
          className={`tf-tab ${tab === 'kyc' ? 'is-active' : ''}`}
          onClick={() => {
            setTab('kyc');
            setError(null);
            setNotice(null);
          }}
        >
          KYC doc
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={tab === 'designs'}
          className={`tf-tab ${tab === 'designs' ? 'is-active' : ''}`}
          onClick={() => {
            setTab('designs');
            setError(null);
            setNotice(null);
          }}
        >
          Catalogue designs
        </button>
      </div>

      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}

      {tab === 'photo' && (
        <label className="tf-field">
          <span>Add studio portfolio photo (JPEG, PNG, or WebP)</span>
          <input
            type="file"
            accept="image/jpeg,image/png,image/webp"
            disabled={busy}
            onChange={(event) => {
              void handleUploadStudioPhoto(event.target.files?.[0]);
              event.target.value = '';
            }}
          />
          {busy && <small className="tf-muted">Uploading…</small>}
        </label>
      )}

      {tab === 'kyc' && (
        <div className="tf-stack" style={{ gap: 10 }}>
          <label className="tf-field">
            <span>Document type</span>
            <select
              className="tf-select"
              value={kycType}
              disabled={busy}
              onChange={(event) => setKycType(event.target.value)}
            >
              {KYC_DOCUMENT_TYPES.map((type) => (
                <option key={type} value={type}>
                  {type}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field">
            <span>Upload file (JPEG, PNG, or PDF)</span>
            <input
              type="file"
              accept="image/jpeg,image/png,application/pdf"
              disabled={busy}
              onChange={(event) => {
                void handleUploadKyc(event.target.files?.[0]);
                event.target.value = '';
              }}
            />
            {busy && <small className="tf-muted">Uploading…</small>}
          </label>
        </div>
      )}

      {tab === 'designs' && (
        <div className="tf-stack" style={{ gap: 14 }}>
          <form onSubmit={handleCreateDesign} className="tf-stack" style={{ gap: 8 }}>
            <label className="tf-field">
              <span>New draft design title</span>
              <input
                type="text"
                required
                maxLength={100}
                value={designTitle}
                disabled={busy}
                onChange={(event) => setDesignTitle(event.target.value)}
                placeholder="e.g. Royal Embroidered Agbada"
              />
            </label>
            <div className="tf-row" style={{ gap: 8 }}>
              <label className="tf-field" style={{ flex: 1 }}>
                <span>Category</span>
                <select
                  className="tf-select"
                  value={designCategory}
                  disabled={busy}
                  onChange={(event) => setDesignCategory(event.target.value)}
                >
                  {DESIGN_CATEGORIES.map((cat) => (
                    <option key={cat} value={cat}>
                      {cat}
                    </option>
                  ))}
                </select>
              </label>
              <label className="tf-field" style={{ flex: 1 }}>
                <span>Price (₦)</span>
                <input
                  type="number"
                  min={1000}
                  step={500}
                  required
                  value={designPriceNaira}
                  disabled={busy}
                  onChange={(event) => setDesignPriceNaira(event.target.value)}
                />
              </label>
              <label className="tf-field" style={{ width: 90 }}>
                <span>Days</span>
                <input
                  type="number"
                  min={1}
                  max={180}
                  required
                  value={designTurnaround}
                  disabled={busy}
                  onChange={(event) => setDesignTurnaround(event.target.value)}
                />
              </label>
            </div>
            <label className="tf-field">
              <span>Description (optional)</span>
              <textarea
                rows={2}
                maxLength={500}
                value={designDescription}
                disabled={busy}
                onChange={(event) => setDesignDescription(event.target.value)}
                placeholder="Fabric notes, embroidery, fit style"
              />
            </label>
            <button className="tf-button tf-button-inline" type="submit" disabled={busy}>
              {busy ? 'Saving…' : 'Create draft design'}
            </button>
          </form>

          <div>
            <h6 style={{ margin: '8px 0', fontSize: 13 }}>Existing catalogue ({designs.length})</h6>
            {designsLoading ? (
              <RingTLoader size={28} />
            ) : designs.length === 0 ? (
              <p className="tf-muted" style={{ fontSize: 13 }}>No designs in this tailor's catalogue yet.</p>
            ) : (
              <ul className="tf-doc-list">
                {designs.map((design) => (
                  <li key={design.designId} style={{ flexDirection: 'column', alignItems: 'stretch', gap: 6 }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
                      <div>
                        <strong>{design.title}</strong>{' '}
                        <span className="tf-muted">
                          · {design.category} · ₦{Math.round(design.priceMinor / 100).toLocaleString()} · {design.turnaroundDays}d
                        </span>
                      </div>
                      <span className={`tf-pill ${design.status === 'Published' ? 'tf-pill-success' : ''}`}>
                        {design.status}
                      </span>
                    </div>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                      <label style={{ fontSize: 12 }}>
                        <span>Add photo ({design.photos.length}/4): </span>
                        <input
                          type="file"
                          accept="image/jpeg,image/png,image/webp"
                          disabled={busy || design.photos.length >= 4}
                          onChange={(event) => {
                            void handleDesignPhoto(design.designId, event.target.files?.[0]);
                            event.target.value = '';
                          }}
                        />
                      </label>
                      {design.status === 'Draft' && (
                        <button
                          type="button"
                          className="tf-button tf-button-inline"
                          disabled={busy || design.photos.length === 0}
                          onClick={() => void handlePublishDesign(design.designId)}
                        >
                          Publish
                        </button>
                      )}
                    </div>
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 6, marginTop: 4 }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                        <label style={{ fontSize: 12 }}>
                          <span>{design.videoUrl ? 'Replace video (1/1): ' : 'Optional video (0/1, MP4/MOV/WebM): '}</span>
                          <input
                            type="file"
                            accept="video/mp4,video/quicktime,video/webm,.mp4,.mov,.webm"
                            disabled={busy}
                            onChange={(event) => {
                              void handleDesignVideo(design.designId, event.target.files?.[0]);
                              event.target.value = '';
                            }}
                          />
                        </label>
                        {design.videoUrl && (
                          <button
                            type="button"
                            className="tf-button tf-button-inline tf-button-ghost"
                            disabled={busy}
                            onClick={() => void handleRemoveDesignVideo(design.designId)}
                          >
                            Remove video
                          </button>
                        )}
                      </div>
                      {design.videoUrl && (
                        <video
                          src={design.videoUrl}
                          controls
                          preload="metadata"
                          style={{ width: '100%', maxHeight: 180, borderRadius: 8, background: 'var(--tf-ink)' }}
                        />
                      )}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </div>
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
