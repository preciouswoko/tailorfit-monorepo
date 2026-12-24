import { useState, type FormEvent } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  FABRIC_INVOICE_DEFAULT_DUE_DAYS,
  FABRIC_INVOICE_MAX_DUE_DAYS,
  FABRIC_INVOICE_REASON_MAX,
  fetchFabricCustody,
  issueFabricInvoice,
  type FabricCustody,
  type FabricInvoice,
} from '../../shared/api/fabricInvoices';
import { invoiceChipClass, invoiceStatusLabel, isInvoiceable, liableCandidates, type LiableCandidate } from './fabricCustody';
import { errorText, formatDate, formatMinor, parseNaira } from './format';

type Saved = (invoice: FabricInvoice, message: string) => void;

/**
 * Raise an invoice: look up the order to see who held the fabric (from the handover PINs), pick the person at fault,
 * then give the amount, the reason they are told and when it is due.
 */
export function RaiseFabricInvoicePanel({ onClose, onSaved }: { onClose: () => void; onSaved: Saved }) {
  const [orderId, setOrderId] = useState('');
  const [custody, setCustody] = useState<FabricCustody | null>(null);
  const [looking, setLooking] = useState(false);
  const [lookupError, setLookupError] = useState<string | null>(null);

  const lookUp = async (event: FormEvent) => {
    event.preventDefault();
    const id = orderId.trim();
    if (!id) return;
    setLooking(true);
    setLookupError(null);
    setCustody(null);
    try {
      setCustody(await fetchFabricCustody(id));
    } catch (err) {
      setLookupError(errorText(err, 'Could not find that order.'));
    } finally {
      setLooking(false);
    }
  };

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Raise fabric invoice">
      <div className="tf-section-head">
        <h3>Raise fabric invoice</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <p className="tf-muted">
        Bill the tailor or rider whose fault damaged or lost the customer's fabric, under the fabric liability agreement
        they accepted. They are emailed and pay by bank transfer. Nothing is taken from their payouts.
      </p>

      <form className="tf-form-stack" onSubmit={(event) => void lookUp(event)}>
        <label className="tf-field">
          <span>Order id</span>
          <input
            className="tf-input tf-mono"
            value={orderId}
            onChange={(event) => setOrderId(event.target.value)}
            disabled={looking}
          />
        </label>
        <div className="tf-decision-buttons">
          <button
            className="tf-button tf-button-secondary tf-button-inline"
            type="submit"
            disabled={looking || !orderId.trim()}
          >
            Look up who held the fabric
          </button>
        </div>
      </form>

      {looking && (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={32} />
          <p>Loading handover records…</p>
        </div>
      )}
      {lookupError && (
        <p className="tf-form-error" role="alert">
          {lookupError}
        </p>
      )}
      {custody && <CustodyAndForm key={custody.orderId} custody={custody} onSaved={onSaved} />}
    </aside>
  );
}

function CustodyAndForm({ custody, onSaved }: { custody: FabricCustody; onSaved: Saved }) {
  const candidates = liableCandidates(custody, formatDate);
  const invoiceable = isInvoiceable(custody.orderStatus);

  return (
    <>
      <dl className="tf-detail-list">
        <dt>Order</dt>
        <dd className="tf-mono">{custody.orderId}</dd>
        <dt>Status</dt>
        <dd>{custody.orderStatus}</dd>
      </dl>

      {!invoiceable && (
        <div className="tf-notice tf-notice-danger" role="alert">
          This order is {custody.orderStatus}. Raise a dispute on it first; invoices can only be raised on disputed
          orders or ones whose dispute was settled.
        </div>
      )}

      {custody.invoices.length > 0 && (
        <>
          <h5 className="tf-panel-heading">Already invoiced</h5>
          <ul className="tf-plain-list">
            {custody.invoices.map((invoice) => (
              <li key={invoice.invoiceId}>
                <span className="tf-mono">{invoice.invoiceId}</span> · {invoice.liableParty} ·{' '}
                {formatMinor(invoice.amountMinor, invoice.currency)}{' '}
                <span className={invoiceChipClass(invoice)}>{invoiceStatusLabel(invoice)}</span>
              </li>
            ))}
          </ul>
        </>
      )}

      {invoiceable && <IssueForm custody={custody} candidates={candidates} onSaved={onSaved} />}
    </>
  );
}

function IssueForm({
  custody,
  candidates,
  onSaved,
}: {
  custody: FabricCustody;
  candidates: LiableCandidate[];
  onSaved: Saved;
}) {
  const [selectedKey, setSelectedKey] = useState<string | null>(null);
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [dueDays, setDueDays] = useState(String(FABRIC_INVOICE_DEFAULT_DUE_DAYS));
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const selected = candidates.find((candidate) => candidate.key === selectedKey && !candidate.blockedReason) ?? null;
  const amountMinor = parseNaira(amount);
  const amountInvalid = amount.trim() !== '' && (amountMinor === null || amountMinor <= 0);
  const dueInDays = /^\d+$/.test(dueDays.trim()) ? Number(dueDays.trim()) : NaN;
  const dueInvalid = !(dueInDays >= 1 && dueInDays <= FABRIC_INVOICE_MAX_DUE_DAYS);
  const locked = busy || confirming;
  const canReview = selected !== null && amountMinor !== null && !amountInvalid && reason.trim().length > 0 && !dueInvalid;

  const save = async () => {
    if (!selected || amountMinor === null) return;
    setBusy(true);
    setError(null);
    try {
      const invoice = await issueFabricInvoice(custody.orderId, {
        liableParty: selected.party,
        tripId: selected.tripId,
        amountMinor,
        reason: reason.trim(),
        dueInDays,
        ...(selected.party === 'Rider' && selected.userId ? { riderUserId: selected.userId } : {}),
      });
      onSaved(
        invoice,
        `${invoice.invoiceId} sent to the ${invoice.liableParty.toLowerCase()} for ${formatMinor(invoice.amountMinor, invoice.currency)}.`,
      );
    } catch (err) {
      setError(errorText(err, 'The invoice could not be raised.'));
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <div className="tf-form-stack">
      <fieldset className="tf-form-stack" disabled={locked}>
        <legend className="tf-panel-heading">Who held the fabric</legend>
        {candidates.map((candidate) => (
          <label key={candidate.key} className="tf-check-row">
            <input
              type="radio"
              name="liable"
              value={candidate.key}
              checked={selectedKey === candidate.key}
              disabled={candidate.blockedReason !== null}
              onChange={() => setSelectedKey(candidate.key)}
            />
            <span>
              <strong>{candidate.label}</strong>
              {candidate.userId && <span className="tf-mono"> {candidate.userId}</span>}
              <br />
              {candidate.detail}
              {candidate.blockedReason && (
                <>
                  <br />
                  <em>Can't be invoiced: {candidate.blockedReason}</em>
                </>
              )}
            </span>
          </label>
        ))}
      </fieldset>

      <label className="tf-field">
        <span>Amount they owe in naira</span>
        <input
          className="tf-input"
          inputMode="decimal"
          value={amount}
          onChange={(event) => setAmount(event.target.value)}
          placeholder="For example 45,000"
          disabled={locked}
        />
      </label>
      {amountInvalid && <p className="tf-form-error">Enter an amount like 45000 or 45000.50.</p>}

      <label className="tf-field">
        <span>Reason (required, sent to them)</span>
        <textarea
          className="tf-textarea"
          maxLength={FABRIC_INVOICE_REASON_MAX}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          placeholder="What happened to the fabric and why they are at fault."
          rows={4}
          disabled={locked}
        />
      </label>
      <div className="tf-field-hint">
        {reason.trim().length}/{FABRIC_INVOICE_REASON_MAX} characters
      </div>

      <label className="tf-field">
        <span>Days to pay</span>
        <input
          className="tf-input"
          inputMode="numeric"
          value={dueDays}
          onChange={(event) => setDueDays(event.target.value)}
          disabled={locked}
        />
      </label>
      {dueInvalid && <p className="tf-form-error">Enter a whole number of days from 1 to {FABRIC_INVOICE_MAX_DUE_DAYS}.</p>}

      {confirming && selected && amountMinor !== null ? (
        <div className="tf-confirm" role="group" aria-label="Confirm invoice">
          <p>
            Invoice the {selected.party.toLowerCase()} <span className="tf-mono">{selected.userId}</span> for{' '}
            <strong>{formatMinor(amountMinor)}</strong>, due in {dueInDays} days? They are emailed straight away.
          </p>
          <div className="tf-decision-buttons">
            <button className="tf-button tf-button-inline" type="button" disabled={busy} onClick={() => void save()}>
              {busy ? 'Sending…' : 'Confirm and send invoice'}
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
            Review invoice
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
