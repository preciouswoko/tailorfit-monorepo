import { useState } from 'react';
import {
  FABRIC_PAYMENT_REFERENCE_MAX,
  FABRIC_WAIVE_REASON_MAX,
  recordFabricInvoicePayment,
  waiveFabricInvoice,
  type FabricInvoice,
} from '../../shared/api/fabricInvoices';
import { invoiceChipClass, invoiceStatusLabel } from './fabricCustody';
import { errorText, formatDate, formatMinor, parseNaira } from './format';
import { ReasonAction } from './shared';

type Saved = (invoice: FabricInvoice, message: string) => void;

/** One invoice: what is owed and why, and (while unpaid) recording a bank transfer or waiving the rest. */
export function FabricInvoicePanel({
  invoice,
  onClose,
  onSaved,
}: {
  invoice: FabricInvoice;
  onClose: () => void;
  onSaved: Saved;
}) {
  const money = (minor: number) => formatMinor(minor, invoice.currency);

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Fabric invoice">
      <div className="tf-section-head">
        <h3>Fabric invoice</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{money(invoice.amountMinor)}</h4>
        <span className={invoiceChipClass(invoice)}>{invoiceStatusLabel(invoice)}</span>
      </div>

      <dl className="tf-detail-list">
        <dt>Invoice</dt>
        <dd className="tf-mono">{invoice.invoiceId}</dd>
        <dt>Order</dt>
        <dd className="tf-mono">{invoice.orderId}</dd>
        <dt>Owed by</dt>
        <dd>
          {invoice.liableParty} <span className="tf-mono">{invoice.userId}</span>
        </dd>
        {invoice.tripId && (
          <>
            <dt>Trip</dt>
            <dd className="tf-mono">{invoice.tripId}</dd>
          </>
        )}
        <dt>Paid</dt>
        <dd>{money(invoice.paidMinor)}</dd>
        <dt>Still owed</dt>
        <dd>{money(invoice.outstandingMinor)}</dd>
        <dt>Reason</dt>
        <dd>{invoice.reason}</dd>
        <dt>Agreement</dt>
        <dd>
          Version {invoice.agreementVersion}, accepted {formatDate(invoice.agreementAcceptedAtUtc)}
        </dd>
        <dt>Issued</dt>
        <dd>{formatDate(invoice.issuedAtUtc)}</dd>
        <dt>Due</dt>
        <dd>{formatDate(invoice.dueAtUtc)}</dd>
        {invoice.paymentReference && (
          <>
            <dt>Last transfer</dt>
            <dd className="tf-mono">{invoice.paymentReference}</dd>
          </>
        )}
        {invoice.settledAtUtc && (
          <>
            <dt>{invoice.status === 'Waived' ? 'Waived' : 'Paid off'}</dt>
            <dd>{formatDate(invoice.settledAtUtc)}</dd>
          </>
        )}
        {invoice.waiveReason && (
          <>
            <dt>Waived because</dt>
            <dd>{invoice.waiveReason}</dd>
          </>
        )}
      </dl>

      {invoice.status === 'Unpaid' ? (
        <>
          <h5 className="tf-panel-heading">Record a bank transfer</h5>
          <RecordPaymentForm invoice={invoice} onSaved={onSaved} />

          <h5 className="tf-panel-heading">Waive what is left</h5>
          <ReasonAction
            label="Waive invoice"
            danger
            maxLength={FABRIC_WAIVE_REASON_MAX}
            placeholder="Why they no longer have to pay. Audit-logged."
            confirmText={`Cancel the ${money(invoice.outstandingMinor)} still owed on ${invoice.invoiceId}? They are told, and this can't be undone.`}
            onConfirm={async (reason) =>
              onSaved(await waiveFabricInvoice(invoice.invoiceId, reason), `${invoice.invoiceId} is waived.`)
            }
          />
        </>
      ) : (
        <p className="tf-muted">
          {invoice.status === 'Paid'
            ? 'This invoice is fully paid.'
            : 'Nothing is owed on this invoice any more. A new invoice can be raised for this order if needed.'}
        </p>
      )}
    </aside>
  );
}

function RecordPaymentForm({ invoice, onSaved }: { invoice: FabricInvoice; onSaved: Saved }) {
  const [amount, setAmount] = useState(String(invoice.outstandingMinor / 100));
  const [reference, setReference] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const amountMinor = parseNaira(amount);
  const amountInvalid =
    amount.trim() !== '' && (amountMinor === null || amountMinor <= 0 || amountMinor > invoice.outstandingMinor);
  const canReview = amountMinor !== null && !amountInvalid && reference.trim().length > 0;
  const money = (minor: number) => formatMinor(minor, invoice.currency);
  const paysOff = amountMinor === invoice.outstandingMinor;

  const save = async () => {
    if (amountMinor === null) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await recordFabricInvoicePayment(invoice.invoiceId, amountMinor, reference.trim());
      onSaved(
        updated,
        updated.status === 'Paid'
          ? `${updated.invoiceId} is fully paid.`
          : `${money(amountMinor)} recorded. ${money(updated.outstandingMinor)} is still owed.`,
      );
    } catch (err) {
      setError(errorText(err, 'The payment could not be recorded.'));
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <div className="tf-form-stack">
      <label className="tf-field">
        <span>Amount received in naira</span>
        <input
          className="tf-input"
          inputMode="decimal"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
          disabled={busy || confirming}
        />
      </label>
      {amountInvalid && (
        <p className="tf-form-error">Enter an amount more than zero and at most {money(invoice.outstandingMinor)}.</p>
      )}

      <label className="tf-field">
        <span>Bank transfer reference</span>
        <input
          className="tf-input tf-mono"
          maxLength={FABRIC_PAYMENT_REFERENCE_MAX}
          value={reference}
          onChange={(event) => setReference(event.target.value)}
          disabled={busy || confirming}
        />
      </label>

      {confirming && amountMinor !== null ? (
        <div className="tf-confirm" role="group" aria-label="Confirm payment">
          <p>
            Record {money(amountMinor)} received for <strong>{invoice.invoiceId}</strong>
            {paysOff ? ' and mark it paid' : ''}? They are told.
          </p>
          <div className="tf-decision-buttons">
            <button className="tf-button tf-button-inline" type="button" disabled={busy} onClick={() => void save()}>
              {busy ? 'Saving…' : paysOff ? 'Confirm and mark paid' : 'Confirm payment'}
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
            {paysOff ? 'Mark paid' : 'Record payment'}
          </button>
        </div>
      )}

      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}
