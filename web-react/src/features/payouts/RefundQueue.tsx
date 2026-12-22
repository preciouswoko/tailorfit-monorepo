import { useCallback, useEffect, useRef, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  fetchRefunds,
  issueRefund,
  REFUND_REASON_MAX,
  REFUND_STATUSES,
  retryRefund,
  type Refund,
} from '../../shared/api/money';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { errorText, formatDate, formatMinor, parseNaira, REFUND_KIND_LABELS, statusChipClass } from './format';
import { Pager, ReasonAction, useDebouncedValue } from './shared';

const PAGE_SIZE = 20;

const REFUND_COLUMNS: CsvColumn<Refund>[] = [
  { header: 'Refund ID', value: (r) => r.refundId },
  { header: 'Order ID', value: (r) => r.orderId },
  { header: 'Payment Reference', value: (r) => r.paymentReference },
  { header: 'Kind', value: (r) => REFUND_KIND_LABELS[r.kind] ?? r.kind },
  { header: 'Amount', value: (r) => formatMinor(r.amountMinor, r.currency) },
  { header: 'Amount (Minor)', value: (r) => r.amountMinor },
  { header: 'Tax (Minor)', value: (r) => r.taxMinor },
  { header: 'Currency', value: (r) => r.currency },
  { header: 'Status', value: (r) => r.status },
  { header: 'Reason', value: (r) => r.reason },
  { header: 'Failure Reason', value: (r) => r.failureReason ?? '' },
  { header: 'Created (UTC)', value: (r) => r.createdAtUtc },
  { header: 'Processed (UTC)', value: (r) => r.processedAtUtc ?? '' },
];

type Panel = { kind: 'issue' } | { kind: 'refund'; refund: Refund } | null;

/** Refunds to customers. Admins issue refunds on disputed orders and retry the ones the provider refused. */
export function RefundQueue({ onChanged }: { onChanged: () => void }) {
  const [status, setStatus] = useState('All');
  const [orderId, setOrderId] = useState('');
  const debouncedOrderId = useDebouncedValue(orderId.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<Refund> | null>(null);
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
      const data = await fetchRefunds({
        status: status === 'All' ? undefined : status,
        orderId: debouncedOrderId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load refunds.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [status, debouncedOrderId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedOrderId]);

  useEffect(() => {
    void load();
  }, [load]);

  const saved = (refund: Refund, message: string) => {
    setNotice(message);
    setPanel({ kind: 'refund', refund });
    onChanged();
    void load();
  };

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchRefunds({
          status: status === 'All' ? undefined : status,
          orderId: debouncedOrderId || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [status, debouncedOrderId]
  );

  return (
    <div className={`tf-split${panel ? ' has-panel' : ''}`}>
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
              {REFUND_STATUSES.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>Order id</span>
            <input
              className="tf-input"
              value={orderId}
              onChange={(event) => {
                setOrderId(event.target.value);
              }}
              placeholder="Filter by one order"
            />
          </label>
          <button
            className="tf-button tf-button-inline"
            type="button"
            onClick={() => {
              setPanel({ kind: 'issue' });
              setNotice(null);
            }}
          >
            Issue refund
          </button>
          <ExportButtons
            filename="tailorfit-refunds"
            columns={REFUND_COLUMNS}
            loadRows={loadAllForExport}
            disabled={loading}
            count={result?.total ?? 0}
          />
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} refunds</span>
        </div>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading refunds…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No refunds match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Refund</th>
                  <th>Order</th>
                  <th>Kind</th>
                  <th>Amount</th>
                  <th>Reason</th>
                  <th>Status</th>
                  <th>Created</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((refund) => (
                  <tr
                    key={refund.refundId}
                    className={
                      panel?.kind === 'refund' && panel.refund.refundId === refund.refundId ? 'is-selected' : undefined
                    }
                    tabIndex={0}
                    onClick={() => setPanel({ kind: 'refund', refund })}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        setPanel({ kind: 'refund', refund });
                      }
                    }}
                  >
                    <td className="tf-mono">{refund.refundId}</td>
                    <td className="tf-mono">{refund.orderId}</td>
                    <td>{REFUND_KIND_LABELS[refund.kind] ?? refund.kind}</td>
                    <td>{formatMinor(refund.amountMinor, refund.currency)}</td>
                    <td>{refund.reason}</td>
                    <td>
                      <span className={statusChipClass(refund.status)}>{refund.status}</span>
                    </td>
                    <td>{formatDate(refund.createdAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>

      {panel?.kind === 'issue' && <IssueRefundPanel onClose={() => setPanel(null)} onSaved={saved} />}
      {panel?.kind === 'refund' && (
        <RefundPanel
          key={`${panel.refund.refundId}-${panel.refund.status}`}
          refund={panel.refund}
          onClose={() => setPanel(null)}
          onSaved={saved}
        />
      )}
    </div>
  );
}

function RefundPanel({
  refund,
  onClose,
  onSaved,
}: {
  refund: Refund;
  onClose: () => void;
  onSaved: (refund: Refund, message: string) => void;
}) {
  const amount = formatMinor(refund.amountMinor, refund.currency);

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Refund">
      <div className="tf-section-head">
        <h3>Refund</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{amount}</h4>
        <span className={statusChipClass(refund.status)}>{refund.status}</span>
      </div>

      <dl className="tf-detail-list">
        <dt>Refund</dt>
        <dd className="tf-mono">{refund.refundId}</dd>
        <dt>Order</dt>
        <dd className="tf-mono">{refund.orderId}</dd>
        <dt>Payment</dt>
        <dd className="tf-mono">{refund.paymentReference}</dd>
        <dt>Kind</dt>
        <dd>{REFUND_KIND_LABELS[refund.kind] ?? refund.kind}</dd>
        <dt>Tax inside</dt>
        <dd>{formatMinor(refund.taxMinor, refund.currency)}</dd>
        <dt>Reason</dt>
        <dd>{refund.reason}</dd>
        <dt>Created</dt>
        <dd>{formatDate(refund.createdAtUtc)}</dd>
        <dt>Processed</dt>
        <dd>{formatDate(refund.processedAtUtc)}</dd>
        {refund.failureReason && (
          <>
            <dt>Failed because</dt>
            <dd>{refund.failureReason}</dd>
          </>
        )}
      </dl>

      {refund.status === 'Failed' ? (
        <ReasonAction
          label="Retry refund"
          maxLength={REFUND_REASON_MAX}
          placeholder="Why it should go through now."
          confirmText={`Send ${amount} back to the customer again? The money comes out of escrow when it's sent.`}
          onConfirm={async (reason) =>
            onSaved(await retryRefund(refund.refundId, reason), `${refund.refundId} will be sent again.`)
          }
        />
      ) : (
        <p className="tf-muted">
          {refund.status === 'Processed'
            ? 'The customer has this money back.'
            : 'This refund is on its way. It is retried automatically if the provider is unreachable.'}
        </p>
      )}
    </aside>
  );
}

function IssueRefundPanel({
  onClose,
  onSaved,
}: {
  onClose: () => void;
  onSaved: (refund: Refund, message: string) => void;
}) {
  const [orderId, setOrderId] = useState('');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const amountMinor = amount.trim() === '' ? null : parseNaira(amount);
  const amountInvalid = amount.trim() !== '' && (amountMinor === null || amountMinor <= 0);
  const canReview = orderId.trim().length > 0 && reason.trim().length > 0 && !amountInvalid;

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const refund = await issueRefund(orderId.trim(), amountMinor, reason.trim());
      onSaved(refund, `Refund of ${formatMinor(refund.amountMinor, refund.currency)} queued for ${refund.orderId}.`);
    } catch (err) {
      setError(errorText(err, 'The refund could not be issued.'));
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Issue refund">
      <div className="tf-section-head">
        <h3>Issue refund</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <p className="tf-muted">
        Refunds come out of the order's escrow. The order must be disputed first (or cancelled, which refunds everything
        by itself).
      </p>

      <label className="tf-field">
        <span>Order id</span>
        <input
          className="tf-input tf-mono"
          value={orderId}
          onChange={(event) => setOrderId(event.target.value)}
          disabled={busy || confirming}
        />
      </label>

      <label className="tf-field">
        <span>Amount in naira (leave empty for everything still held)</span>
        <input
          className="tf-input"
          inputMode="decimal"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
          placeholder="For example 15,000"
          disabled={busy || confirming}
        />
      </label>
      {amountInvalid && <p className="tf-form-error">Enter an amount like 15000 or 15000.50.</p>}

      <label className="tf-field">
        <span>Reason (required, shown to the customer)</span>
        <textarea
          className="tf-textarea"
          maxLength={REFUND_REASON_MAX}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          rows={3}
          disabled={busy || confirming}
        />
      </label>
      <div className="tf-field-hint">
        {reason.trim().length}/{REFUND_REASON_MAX} characters
      </div>

      {confirming ? (
        <div className="tf-confirm" role="group" aria-label="Confirm refund">
          <p>
            Refund {amountMinor === null ? 'everything still held' : formatMinor(amountMinor)} on{' '}
            <strong>{orderId.trim()}</strong>? This can't be undone once the provider sends it.
          </p>
          <div className="tf-decision-buttons">
            <button
              className="tf-button tf-button-danger tf-button-inline"
              type="button"
              disabled={busy}
              onClick={() => void save()}
            >
              {busy ? 'Issuing…' : 'Confirm refund'}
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
            disabled={!canReview}
            onClick={() => {
              setError(null);
              setConfirming(true);
            }}
          >
            Review refund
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
