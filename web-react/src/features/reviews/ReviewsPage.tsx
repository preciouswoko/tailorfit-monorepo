import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  deleteAdminReview,
  fetchAdminReviews,
  moderateAdminReview,
  type AdminReview,
  type PagedResponse,
} from '../../shared/api/client';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { useDebouncedValue } from '../payouts/shared';

const STATUSES = ['All', 'Published', 'Hidden'];
const CONDITIONS = ['All', 'Excellent', 'Good', 'Fair', 'Poor'];
const PAGE_SIZE = 20;

const REVIEW_COLUMNS: CsvColumn<AdminReview>[] = [
  { header: 'Review ID', value: (r) => r.reviewId },
  { header: 'Order ID', value: (r) => r.orderId },
  { header: 'Order Title', value: (r) => r.orderTitle },
  { header: 'Design ID', value: (r) => r.designId ?? '' },
  { header: 'Customer Name', value: (r) => r.customerName },
  { header: 'Customer Email', value: (r) => r.customerEmail ?? '' },
  { header: 'Rating (1-5)', value: (r) => r.rating },
  { header: 'Condition', value: (r) => r.condition },
  { header: 'Comment', value: (r) => r.comment ?? '' },
  { header: 'Photos', value: (r) => r.photos.length },
  { header: 'Status', value: (r) => r.status },
  { header: 'Moderation Note', value: (r) => r.adminModerationNote ?? '' },
  { header: 'Created (UTC)', value: (r) => r.createdAtUtc },
];

function starsText(rating: number): string {
  const clamped = Math.max(1, Math.min(5, rating));
  return '★'.repeat(clamped) + '☆'.repeat(5 - clamped);
}

function conditionChipClass(condition: string): string {
  switch (condition) {
    case 'Excellent':
      return 'tf-chip tf-chip-verified';
    case 'Good':
      return 'tf-chip';
    case 'Fair':
      return 'tf-chip tf-chip-warning';
    case 'Poor':
      return 'tf-chip tf-chip-rejected';
    default:
      return 'tf-chip';
  }
}

export function ReviewsPage() {
  const [status, setStatus] = useState('All');
  const [condition, setCondition] = useState('All');
  const [maxRating, setMaxRating] = useState<string>('');
  const [search, setSearch] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminReview> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<AdminReview | null>(null);
  const [moderationNote, setModerationNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAdminReviews({
        status,
        condition,
        maxRating: maxRating ? Number(maxRating) : undefined,
        search: debouncedSearch || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      // A slower answer to an earlier search must not replace this one.
      if (seq !== requestSeqRef.current) return;
      setResult(data);
      setSelected((current) => data.items.find((r) => r.reviewId === current?.reviewId) ?? null);
    } catch (err) {
      if (seq === requestSeqRef.current) setError(err instanceof Error ? err.message : 'Could not load reviews.');
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [status, condition, maxRating, debouncedSearch, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const selectReview = (review: AdminReview) => {
    setSelected(review);
    setModerationNote(review.adminModerationNote ?? '');
    setNotice(null);
  };

  const handleModerate = async (nextStatus: 'Published' | 'Hidden') => {
    if (!selected) return;
    setBusy(true);
    setNotice(null);
    try {
      const updated = await moderateAdminReview(selected.reviewId, {
        status: nextStatus,
        moderationNote: moderationNote.trim() || null,
      });
      setSelected(updated);
      setNotice(
        nextStatus === 'Hidden'
          ? 'Review hidden from public design pages and excluded from rating averages.'
          : 'Review published and included in design rating averages.'
      );
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not moderate review.');
    } finally {
      setBusy(false);
    }
  };

  const handleDelete = async () => {
    if (!selected) return;
    if (!window.confirm('Permanently delete this review and all of its uploaded photos?')) return;
    setBusy(true);
    setNotice(null);
    try {
      await deleteAdminReview(selected.reviewId);
      setSelected(null);
      setNotice('Review deleted and design rating average recalculated.');
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not delete review.');
    } finally {
      setBusy(false);
    }
  };

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchAdminReviews({
          status,
          condition,
          maxRating: maxRating ? Number(maxRating) : undefined,
          search: debouncedSearch || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [status, condition, maxRating, debouncedSearch]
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
                onChange={(e) => {
                  setStatus(e.target.value);
                  setPage(1);
                }}
              >
                {STATUSES.map((opt) => (
                  <option key={opt} value={opt}>
                    {opt}
                  </option>
                ))}
              </select>
            </label>

            <label className="tf-field tf-field-inline">
              <span>Condition</span>
              <select
                className="tf-select"
                value={condition}
                onChange={(e) => {
                  setCondition(e.target.value);
                  setPage(1);
                }}
              >
                {CONDITIONS.map((opt) => (
                  <option key={opt} value={opt}>
                    {opt}
                  </option>
                ))}
              </select>
            </label>

            <label className="tf-field tf-field-inline">
              <span>Rating</span>
              <select
                className="tf-select"
                value={maxRating}
                onChange={(e) => {
                  setMaxRating(e.target.value);
                  setPage(1);
                }}
              >
                <option value="">All ratings</option>
                <option value="2">1–2 stars (Low)</option>
                <option value="3">1–3 stars</option>
              </select>
            </label>

            <label className="tf-field tf-field-grow">
              <span>Search</span>
              <input
                className="tf-input"
                type="search"
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setPage(1);
                }}
                placeholder="Customer email, order ID, or comment"
              />
            </label>

            <ExportButtons
              filename="tailorfit-reviews"
              columns={REVIEW_COLUMNS}
              loadRows={loadAllForExport}
              disabled={loading}
              count={total}
            />
            <span className="tf-pill tf-toolbar-count">{total} reviews</span>
          </div>

          {notice && (
            <div className="tf-notice" role="status">
              {notice}
            </div>
          )}

          {loading ? (
            <div className="tf-inline-state" aria-live="polite">
              <RingTLoader size={40} />
              <p>Loading customer reviews…</p>
            </div>
          ) : error ? (
            <div className="tf-inline-state" role="alert">
              <p>{error}</p>
              <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
                Retry
              </button>
            </div>
          ) : !result || result.items.length === 0 ? (
            <p className="tf-empty">No reviews match these filters.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Customer</th>
                    <th>Order / Garment</th>
                    <th>Rating</th>
                    <th>Condition</th>
                    <th>Photos</th>
                    <th>Status</th>
                    <th>Date</th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((review) => (
                    <tr
                      key={review.reviewId}
                      className={selected?.reviewId === review.reviewId ? 'is-selected' : undefined}
                      tabIndex={0}
                      onClick={() => selectReview(review)}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter' || e.key === ' ') {
                          e.preventDefault();
                          selectReview(review);
                        }
                      }}
                    >
                      <td>
                        <div>{review.customerName}</div>
                        <div className="tf-muted" style={{ fontSize: 12 }}>
                          {review.customerEmail ?? review.customerUserId}
                        </div>
                      </td>
                      <td>
                        <div>{review.orderTitle}</div>
                        <div className="tf-muted tf-mono" style={{ fontSize: 12 }}>
                          {review.orderId}
                        </div>
                      </td>
                      <td>
                        <strong style={{ color: 'var(--tf-gold)' }}>{starsText(review.rating)}</strong>{' '}
                        <span className="tf-muted">({review.rating}/5)</span>
                      </td>
                      <td>
                        <span className={conditionChipClass(review.condition)}>{review.condition}</span>
                      </td>
                      <td>{review.photos.length}</td>
                      <td>
                        <span
                          className={`tf-chip ${
                            review.status === 'Published' ? 'tf-chip-verified' : 'tf-chip-warning'
                          }`}
                        >
                          {review.status}
                        </span>
                      </td>
                      <td>{new Date(review.createdAtUtc).toLocaleDateString()}</td>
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
        </div>
      </div>

      {selected && (
        <aside className="tf-card tf-panel" aria-label="Review moderation">
          <div className="tf-section-head">
            <h3>Review moderation</h3>
            <button className="tf-link-button" type="button" onClick={() => setSelected(null)}>
              Close
            </button>
          </div>

          <div className="tf-detail-title">
            <h4>{selected.orderTitle}</h4>
            <span
              className={`tf-chip ${
                selected.status === 'Published' ? 'tf-chip-verified' : 'tf-chip-warning'
              }`}
            >
              {selected.status}
            </span>
          </div>

          <dl className="tf-detail-list">
            <dt>Rating</dt>
            <dd>
              <strong style={{ color: 'var(--tf-gold)' }}>{starsText(selected.rating)}</strong> ({selected.rating}/5)
            </dd>
            <dt>Garment condition</dt>
            <dd>
              <span className={conditionChipClass(selected.condition)}>{selected.condition}</span>
            </dd>
            <dt>Customer</dt>
            <dd>
              <Link className="tf-table-link" to={`/users?user=${encodeURIComponent(selected.customerUserId)}`}>
                {selected.customerName} ({selected.customerEmail ?? selected.customerUserId})
              </Link>
            </dd>
            <dt>Order</dt>
            <dd>
              <Link className="tf-table-link tf-mono" to={`/orders/${encodeURIComponent(selected.orderId)}`}>
                {selected.orderId}
              </Link>
            </dd>
            <dt>Submitted</dt>
            <dd>{new Date(selected.createdAtUtc).toLocaleString()}</dd>
          </dl>

          <h5 className="tf-panel-heading">Customer review</h5>
          <p className="tf-panel-text">{selected.comment?.trim() || 'No written comment.'}</p>

          <h5 className="tf-panel-heading">Photos of received garment ({selected.photos.length})</h5>
          {selected.photos.length === 0 ? (
            <p className="tf-muted">No photos uploaded with this review.</p>
          ) : (
            <div className="tf-photo-grid">
              {selected.photos.map((photo) =>
                photo.url ? (
                  <a key={photo.photoId} href={photo.url} target="_blank" rel="noreferrer">
                    <img src={photo.url} alt="Delivered garment review photo" />
                  </a>
                ) : (
                  <span key={photo.photoId} className="tf-photo-missing">
                    Link unavailable
                  </span>
                )
              )}
            </div>
          )}

          <div className="tf-confirm" style={{ marginTop: 18 }}>
            <label className="tf-field">
              <span>Moderation note (internal audit trail)</span>
              <textarea
                className="tf-textarea"
                rows={3}
                maxLength={500}
                value={moderationNote}
                onChange={(e) => setModerationNote(e.target.value)}
                placeholder="Optional reason for hiding or restoring this review."
              />
            </label>

            <div className="tf-decision-buttons" style={{ marginTop: 10 }}>
              {selected.status === 'Published' ? (
                <button
                  type="button"
                  className="tf-button tf-button-secondary tf-button-inline"
                  disabled={busy}
                  onClick={() => void handleModerate('Hidden')}
                >
                  {busy ? 'Saving…' : 'Hide review'}
                </button>
              ) : (
                <button
                  type="button"
                  className="tf-button tf-button-inline"
                  disabled={busy}
                  onClick={() => void handleModerate('Published')}
                >
                  {busy ? 'Saving…' : 'Restore / Publish'}
                </button>
              )}
              <button
                type="button"
                className="tf-button tf-button-danger tf-button-inline"
                disabled={busy}
                onClick={() => void handleDelete()}
              >
                Delete permanently
              </button>
            </div>
          </div>
        </aside>
      )}
    </div>
  );
}
