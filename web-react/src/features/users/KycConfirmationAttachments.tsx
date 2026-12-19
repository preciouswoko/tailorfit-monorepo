import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  deleteKycConfirmation,
  fetchKycConfirmations,
  requestKycConfirmationUpload,
  type KycConfirmationAttachment,
  type KycConfirmationSubjectType,
} from '../../shared/api/kyc';
import { uploadFileToPresignedUrl } from '../../shared/api/tailorUploads';

const ALLOWED_TYPES = new Set(['image/jpeg', 'image/png', 'image/webp', 'application/pdf']);
const NOTE_MAX = 500;

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

function formatDate(value: string): string {
  return new Date(value).toLocaleString();
}

export function KycConfirmationAttachments({
  subjectType,
  subjectId,
  disabled = false,
}: {
  subjectType: KycConfirmationSubjectType;
  subjectId: string;
  disabled?: boolean;
}) {
  const [items, setItems] = useState<KycConfirmationAttachment[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState('');
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setItems(await fetchKycConfirmations(subjectType, subjectId));
    } catch (err) {
      setError(errorText(err, 'Could not load confirmation attachments.'));
    } finally {
      setLoading(false);
    }
  }, [subjectType, subjectId]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleFile = async (file: File | undefined) => {
    if (!file) return;
    if (!ALLOWED_TYPES.has(file.type)) {
      setUploadError('Supported formats: JPEG, PNG, WebP, or PDF.');
      return;
    }

    setBusy(true);
    setUploadError(null);
    setNotice(null);
    try {
      const slot = await requestKycConfirmationUpload({
        subjectType,
        subjectId,
        contentType: file.type,
        fileName: file.name,
        note: note.trim() || null,
      });
      await uploadFileToPresignedUrl(slot.uploadUrl, file);
      setNote('');
      setNotice(`Attached "${file.name}" (admin-only, audit-logged).`);
      await load();
    } catch (err) {
      setUploadError(errorText(err, 'Could not upload confirmation attachment.'));
    } finally {
      setBusy(false);
    }
  };

  const handleDelete = async (attachment: KycConfirmationAttachment) => {
    if (!window.confirm(`Remove confirmation attachment "${attachment.fileName}"?`)) return;
    setBusy(true);
    setUploadError(null);
    setNotice(null);
    try {
      await deleteKycConfirmation(attachment.attachmentId);
      setNotice(`Removed "${attachment.fileName}".`);
      await load();
    } catch (err) {
      setUploadError(errorText(err, 'Could not remove attachment.'));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div style={{ marginTop: 18, paddingTop: 14, borderTop: '1px solid var(--tf-border)' }}>
      <div className="tf-section-head" style={{ marginBottom: 6 }}>
        <h5 className="tf-panel-heading" style={{ margin: 0 }}>
          Confirmation attachments (optional)
        </h5>
        <button
          className="tf-link-button"
          type="button"
          onClick={() => void load()}
          disabled={loading || busy || disabled}
        >
          Refresh
        </button>
      </div>
      <p className="tf-muted" style={{ fontSize: 13, marginBottom: 10 }}>
        Attach screenshots or confirmation slips from manual checks (NIMC, CAC, FRSC, phone call).
        Admin-only; never shown to users.
      </p>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={28} />
          <p>Loading attachments…</p>
        </div>
      ) : error ? (
        <div className="tf-inline-state" role="alert">
          <p>{error}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : items.length === 0 ? (
        <p className="tf-muted" style={{ marginBottom: 10 }}>
          No confirmation files attached yet.
        </p>
      ) : (
        <ul className="tf-doc-list" style={{ marginBottom: 12 }}>
          {items.map((item) => (
            <li key={item.attachmentId}>
              <div>
                <strong>{item.fileName}</strong>
                <div className="tf-muted" style={{ fontSize: 12 }}>
                  {formatDate(item.uploadedAtUtc)}
                  {item.note ? ` · ${item.note}` : ''}
                </div>
              </div>
              <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
                {item.downloadUrl ? (
                  <a href={item.downloadUrl} target="_blank" rel="noreferrer">
                    Open file
                  </a>
                ) : (
                  <span className="tf-muted">Link unavailable</span>
                )}
                <button
                  className="tf-link-button"
                  type="button"
                  disabled={busy || disabled}
                  onClick={() => void handleDelete(item)}
                >
                  Remove
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}

      <div className="tf-stack" style={{ gap: 8 }}>
        <label className="tf-field">
          <span>Note (optional)</span>
          <input
            type="text"
            maxLength={NOTE_MAX}
            value={note}
            disabled={busy || disabled}
            onChange={(event) => setNote(event.target.value)}
            placeholder="e.g. Verified on NIMC portal"
          />
        </label>
        <label className="tf-field">
          <span>Upload confirmation file (JPEG, PNG, WebP, or PDF)</span>
          <input
            type="file"
            accept="image/jpeg,image/png,image/webp,application/pdf"
            disabled={busy || disabled}
            onChange={(event) => {
              void handleFile(event.target.files?.[0]);
              event.target.value = '';
            }}
          />
          {busy && <small className="tf-muted">Uploading…</small>}
        </label>
      </div>

      {uploadError && (
        <p className="tf-form-error" role="alert">
          {uploadError}
        </p>
      )}
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
    </div>
  );
}
