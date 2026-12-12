import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import { issueRefund, REFUND_REASON_MAX } from '../../shared/api/money';
import { fetchOrderMoney, type OrderMoney } from '../../shared/api/orders';
import { errorText, formatDate, formatMinor, parseNaira, PURPOSE_LABELS, REFUND_KIND_LABELS, statusChipClass } from '../payouts/format';
import { ReasonAction } from '../payouts/shared';

/** Admins refund disputed or cancelled orders (a cancelled order refunds what is left by itself). */
const REFUNDABLE = ['Disputed', 'Cancelled'];
/** Fabric damage invoices can be raised once a dispute is open or settled. */
const INVOICEABLE = ['Disputed', 'Rework', 'Completed', 'Cancelled'];

/** What the customer paid, what escrow still holds, and every payout and refund on the order. */
export function OrderMoneyCard({ orderId, orderStatus }: { orderId: string; orderStatus: string }) {
  const [money, setMoney] = useState<OrderMoney | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setMoney(await fetchOrderMoney(orderId));
    } catch (err) {
      setError(errorText(err, 'Could not load the money on this order.'));
    }
  }, [orderId]);

  useEffect(() => {
    void load();
  }, [load]);

  if (error)
    return (
      <div className="tf-card tf-inline-state" role="alert">
        <p>{error}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
          Retry
        </button>
      </div>
    );
  if (!money)
    return (
      <div className="tf-card tf-inline-state">
        <RingTLoader size={32} />
      </div>
    );

  const currency = money.payments[0]?.currency ?? 'NGN';
  const payouts = money.payouts ?? [];
  const refunds = money.refunds ?? [];

  return (
    <div className="tf-card tf-form-stack">
      <div className="tf-section-head">
        <h3 className="tf-panel-heading">Money</h3>
        <div className="tf-inline-row">
          <Link className="tf-table-link" to={`/payouts?tab=refunds`}>
            Refund queue
          </Link>
          {INVOICEABLE.includes(orderStatus) && (
            <Link className="tf-table-link" to={`/payouts?tab=fabric`}>
              Fabric damage invoices
            </Link>
          )}
        </div>
      </div>

      <div className="tf-mini-grid">
        <div className="tf-mini">
          <span>Customer paid</span>
          <strong>{formatMinor(money.payments.filter((p) => p.status === 'Succeeded').reduce((sum, p) => sum + p.amountMinor, 0), currency)}</strong>
        </div>
        <div className="tf-mini">
          <span>Held in escrow now</span>
          <strong>{formatMinor(money.escrowBalanceMinor, currency)}</strong>
        </div>
        <div className="tf-mini">
          <span>Tax inside the total</span>
          <strong>{formatMinor(money.taxMinor, currency)}</strong>
        </div>
      </div>

      <MoneyTable
        title="Payments"
        empty="No payment yet."
        rows={money.payments.map((p) => ({
          key: p.paymentId,
          what: `${p.provider} ${p.reference}`,
          amount: formatMinor(p.amountMinor, p.currency),
          status: p.status,
          when: formatDate(p.paidAtUtc ?? p.createdAtUtc),
        }))}
      />
      <MoneyTable
        title="Payouts"
        empty="Nobody has been paid from this order yet."
        rows={payouts.map((p) => ({
          key: p.payoutId,
          what: `${PURPOSE_LABELS[p.purpose] ?? p.purpose} · ${p.userId}`,
          amount: formatMinor(p.amountMinor, p.currency),
          status: p.status,
          when: formatDate(p.paidAtUtc ?? p.createdAtUtc),
        }))}
      />
      <MoneyTable
        title="Refunds"
        empty="No refunds."
        rows={refunds.map((r) => ({
          key: r.refundId,
          what: `${REFUND_KIND_LABELS[r.kind] ?? r.kind} · ${r.reason}`,
          amount: formatMinor(r.amountMinor, r.currency),
          status: r.status,
          when: formatDate(r.processedAtUtc ?? r.createdAtUtc),
        }))}
      />

      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      {REFUNDABLE.includes(orderStatus) && money.escrowBalanceMinor > 0 && (
        <RefundForm
          orderId={orderId}
          heldMinor={money.escrowBalanceMinor}
          currency={currency}
          onIssued={(message) => {
            setNotice(message);
            void load();
          }}
        />
      )}
    </div>
  );
}

function MoneyTable({
  title,
  empty,
  rows,
}: {
  title: string;
  empty: string;
  rows: Array<{ key: string; what: string; amount: string; status: string; when: string }>;
}) {
  return (
    <div>
      <h4>{title}</h4>
      {rows.length === 0 ? (
        <p className="tf-muted">{empty}</p>
      ) : (
        <div className="tf-table-wrap">
          <table className="tf-table">
            <tbody>
              {rows.map((row) => (
                <tr key={row.key}>
                  <td>{row.what}</td>
                  <td>{row.amount}</td>
                  <td>
                    <span className={statusChipClass(row.status)}>{row.status}</span>
                  </td>
                  <td>{row.when}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

function RefundForm({
  orderId,
  heldMinor,
  currency,
  onIssued,
}: {
  orderId: string;
  heldMinor: number;
  currency: string;
  onIssued: (message: string) => void;
}) {
  const [amount, setAmount] = useState('');
  const amountMinor = amount.trim() === '' ? null : parseNaira(amount);
  const invalid = amount.trim() !== '' && (amountMinor === null || amountMinor <= 0 || amountMinor > heldMinor);
  const shown = formatMinor(amountMinor ?? heldMinor, currency);

  return (
    <div className="tf-form-stack">
      <h4>Refund the customer</h4>
      <label className="tf-field">
        <span>Amount in naira (leave empty for everything still held, {formatMinor(heldMinor, currency)})</span>
        <input
          className="tf-input"
          inputMode="decimal"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
          placeholder="For example 15,000"
        />
      </label>
      {invalid && <p className="tf-form-error">Enter an amount up to what escrow still holds.</p>}
      {!invalid && (
        <ReasonAction
          label="Issue refund"
          danger
          maxLength={REFUND_REASON_MAX}
          placeholder="Shown to the customer."
          confirmText={`Send ${shown} back to the customer from this order's escrow?`}
          onConfirm={async (reason) => {
            const refund = await issueRefund(orderId, amountMinor, reason);
            setAmount('');
            onIssued(`Refund of ${formatMinor(refund.amountMinor, refund.currency)} queued.`);
          }}
        />
      )}
    </div>
  );
}
