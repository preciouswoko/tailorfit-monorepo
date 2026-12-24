import { useState } from 'react';
import { DEBT_PAYMENT_REFERENCE_MAX, recordTailorDebtPayment, type TailorDebt } from '../../shared/api/tailorDebts';
import { errorText, formatMinor, parseNaira } from './format';

/** Records a bank transfer a tailor made towards what they owe, after a second click to confirm. */
export function RecordDebtPaymentForm({
  debt,
  onRecorded,
}: {
  debt: TailorDebt;
  onRecorded: (updated: TailorDebt, message: string) => void;
}) {
  const [amount, setAmount] = useState('');
  const [reference, setReference] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const amountMinor = parseNaira(amount);
  const tooMuch = amountMinor !== null && amountMinor > debt.owedMinor;
  const ready = amountMinor !== null && amountMinor > 0 && !tooMuch && reference.trim().length > 0;
  const locked = busy || confirming;

  const save = async () => {
    if (amountMinor === null) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await recordTailorDebtPayment(debt.tailorUserId, { amountMinor, reference: reference.trim() });
      setAmount('');
      setReference('');
      onRecorded(updated, `Recorded ${formatMinor(amountMinor, debt.currency)}. The tailor has been told.`);
    } catch (err) {
      setError(errorText(err, 'Could not record this payment.'));
    } finally {
      setBusy(false);
      setConfirming(false);
    }
  };

  return (
    <div className="tf-form-stack">
      <div className="tf-mini-heading">Record a bank transfer</div>
      <label className="tf-field">
        <span>Amount received in naira</span>
        <input
          className="tf-input"
          inputMode="decimal"
          placeholder="For example 45,000"
          value={amount}
          disabled={locked}
          onChange={(event) => setAmount(event.target.value)}
        />
      </label>
      {tooMuch && (
        <p className="tf-form-error">They owe {formatMinor(debt.owedMinor, debt.currency)}. Record at most that.</p>
      )}
      <label className="tf-field">
        <span>Bank transfer reference (required)</span>
        <input
          className="tf-input tf-mono"
          maxLength={DEBT_PAYMENT_REFERENCE_MAX}
          value={reference}
          disabled={locked}
          onChange={(event) => setReference(event.target.value)}
        />
      </label>
      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
      {confirming && amountMinor !== null ? (
        <div className="tf-confirm" role="group" aria-label="Confirm payment received">
          <p>
            Has <strong>{formatMinor(amountMinor, debt.currency)}</strong> arrived in the TailorFit account? This cannot be
            undone here.
          </p>
          <div className="tf-decision-buttons">
            <button className="tf-button tf-button-inline" type="button" disabled={busy} onClick={() => void save()}>
              {busy ? 'Saving…' : 'Yes, record it'}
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
            disabled={!ready}
            onClick={() => {
              setError(null);
              setConfirming(true);
            }}
          >
            Record payment
          </button>
        </div>
      )}
    </div>
  );
}
