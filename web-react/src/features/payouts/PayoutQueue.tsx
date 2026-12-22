import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  holdPayout,
  fetchPayouts,
  PAYOUT_REASON_MAX,
  PAYOUT_STATUSES,
  resumePayout,
  type Payout,
} from '../../shared/api/money';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { errorText, formatDate, formatMinor, PURPOSE_LABELS, statusChipClass } from './format';
import { Pager, ReasonAction, useDebouncedValue } from './shared';
import { TailorDebtPanel } from './TailorDebtPanel';

const PAGE_SIZE = 20;

const PAYOUT_COLUMNS: CsvColumn<Payout>[] = [
  { header: 'Payout ID', value: (p) => p.payoutId },
  { header: 'Payee Kind', value: (p) => p.kind },
  { header: 'Payee User ID', value: (p) => p.userId },
  { header: 'Purpose', value: (p) => PURPOSE_LABELS[p.purpose] ?? p.purpose },
  { header: 'Order ID', value: (p) => p.orderId },
  { header: 'Trip ID', value: (p) => p.tripId ?? '' },
  { header: 'Amount', value: (p) => formatMinor(p.amountMinor, p.currency) },
  { header: 'Amount (Minor)', value: (p) => p.amountMinor },
  { header: 'Currency', value: (p) => p.currency },
  { header: 'Status', value: (p) => p.status },
  { header: 'Attempts', value: (p) => p.attempts },
  { header: 'Blocked / Hold / Failure Reason', value: (p) => p.failureReason ?? p.holdReason ?? p.blockedReason ?? '' },
  { header: 'Created (UTC)', value: (p) => p.createdAtUtc },
  { header: 'Sent (UTC)', value: (p) => p.sentAtUtc ?? '' },
  { header: 'Paid (UTC)', value: (p) => p.paidAtUtc ?? '' },
];

/**
 * Every payout to tailors and riders. Payouts are sent automatically; an admin holds a queued one to stop it, and
 * resumes a held or failed one to send it again.
 */
export function PayoutQueue({ onChanged }: { onChanged: () => void }) {
  const [status, setStatus] = useState('Queued');
  const [userId, setUserId] = useState('');
  const debouncedUserId = useDebouncedValue(userId.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<Payout> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<Payout | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchPayouts({
        status: status === 'All' ? undefined : status,
        userId: debouncedUserId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load payouts.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [status, debouncedUserId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedUserId]);

  useEffect(() => {
    void load();
  }, [load]);

  const saved = (payout: Payout, message: string) => {
    setNotice(message);
    setSelected(payout);
    onChanged();
    void load();
  };

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchPayouts({
          status: status === 'All' ? undefined : status,
          userId: debouncedUserId || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [status, debouncedUserId]
  );

  return (
    <div className={`tf-split${selected ? ' has-panel' : ''}`}>
      <div className="tf-card">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Status</span>
            <select
              className="tf-select"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value);
                setPage(1);
              }}
            >
              <option value="All">All</option>
              {PAYOUT_STATUSES.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>Payee user id</span>
            <input
              className="tf-input"
              value={userId}
              onChange={(event) => {
                setUserId(event.target.value);
              }}
              placeholder="Filter by one tailor or rider"
            />
          </label>
          <ExportButtons
            filename="tailorfit-payouts"
            columns={PAYOUT_COLUMNS}
            loadRows={loadAllForExport}
            disabled={loading}
            count={result?.total ?? 0}
          />
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} payouts</span>
        </div>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading payouts…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No payouts match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Payout</th>
                  <th>Payee</th>
                  <th>For</th>
                  <th>Amount</th>
                  <th>Status</th>
                  <th>Created</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((payout) => (
                  <tr
                    key={payout.payoutId}
                    className={selected?.payoutId === payout.payoutId ? 'is-selected' : undefined}
                    tabIndex={0}
                    onClick={() => setSelected(payout)}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        setSelected(payout);
                      }
                    }}
                  >
                    <td className="tf-mono">{payout.payoutId}</td>
                    <td>
                      <span className="tf-chip">{payout.kind}</span>
                      <div className="tf-mono tf-muted">{payout.userId}</div>
                    </td>
                    <td>
                      {PURPOSE_LABELS[payout.purpose] ?? payout.purpose}
                      <div className="tf-mono tf-muted">{payout.orderId}</div>
                    </td>
                    <td>{formatMinor(payout.amountMinor, payout.currency)}</td>
                    <td>
                      <span className={statusChipClass(payout.status)}>{payout.status}</span>
                      {payout.blockedReason && <div className="tf-muted">{payout.blockedReason}</div>}
                    </td>
                    <td>{formatDate(payout.createdAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>

      {selected && (
        <PayoutPanel
          key={`${selected.payoutId}-${selected.status}`}
          payout={selected}
          onClose={() => setSelected(null)}
          onSaved={saved}
        />
      )}
    </div>
  );
}

function PayoutPanel({
  payout,
  onClose,
  onSaved,
}: {
  payout: Payout;
  onClose: () => void;
  onSaved: (payout: Payout, message: string) => void;
}) {
  const amount = formatMinor(payout.amountMinor, payout.currency);

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Payout">
      <div className="tf-section-head">
        <h3>Payout</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{amount}</h4>
        <span className={statusChipClass(payout.status)}>{payout.status}</span>
      </div>

      <dl className="tf-detail-list">
        <dt>Payout</dt>
        <dd className="tf-mono">{payout.payoutId}</dd>
        <dt>Payee</dt>
        <dd>
          {payout.kind}{' '}
          <Link className="tf-table-link tf-mono" to={`/users?user=${encodeURIComponent(payout.userId)}`}>
            {payout.userId}
          </Link>
        </dd>
        <dt>For</dt>
        <dd>{PURPOSE_LABELS[payout.purpose] ?? payout.purpose}</dd>
        <dt>Order</dt>
        <dd className="tf-mono">{payout.orderId}</dd>
        {payout.tripId && (
          <>
            <dt>Trip</dt>
            <dd className="tf-mono">{payout.tripId}</dd>
          </>
        )}
        <dt>Attempts</dt>
        <dd>{payout.attempts}</dd>
        <dt>Created</dt>
        <dd>{formatDate(payout.createdAtUtc)}</dd>
        <dt>Sent</dt>
        <dd>{formatDate(payout.sentAtUtc)}</dd>
        <dt>Paid</dt>
        <dd>{formatDate(payout.paidAtUtc)}</dd>
        {payout.blockedReason && (
          <>
            <dt>Waiting because</dt>
            <dd>{payout.blockedReason}</dd>
          </>
        )}
        {payout.holdReason && (
          <>
            <dt>Held because</dt>
            <dd>{payout.holdReason}</dd>
          </>
        )}
        {payout.failureReason && (
          <>
            <dt>Failed because</dt>
            <dd>{payout.failureReason}</dd>
          </>
        )}
      </dl>

      {payout.status === 'Queued' && (
        <ReasonAction
          label="Hold payout"
          danger
          maxLength={PAYOUT_REASON_MAX}
          placeholder="For example: checking a fabric damage claim on this order."
          confirmText={`Hold ${amount}? It won't be sent until an admin resumes it.`}
          onConfirm={async (reason) =>
            onSaved(await holdPayout(payout.payoutId, reason), `${payout.payoutId} is on hold.`)
          }
        />
      )}

      {(payout.status === 'Held' || payout.status === 'Failed') && (
        <ReasonAction
          label={payout.status === 'Failed' ? 'Retry payout' : 'Approve and resume'}
          maxLength={PAYOUT_REASON_MAX}
          placeholder="Why it is safe to send now."
          confirmText={`Send ${amount} to the payee's verified bank account on the next payout run?`}
          onConfirm={async (reason) =>
            onSaved(await resumePayout(payout.payoutId, reason), `${payout.payoutId} is back in the queue.`)
          }
        />
      )}

      {(payout.status === 'Sending' || payout.status === 'Sent' || payout.status === 'Paid') && (
        <p className="tf-muted">This payout is already with the bank, so it can't be held.</p>
      )}

      {payout.kind === 'Tailor' && <TailorDebtPanel tailorUserId={payout.userId} />}
    </aside>
  );
}
