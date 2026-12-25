import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchAdminTailorDebt,
  WAIVE_DEBT_REASON_MAX,
  waiveTailorDebt,
  type TailorDebt,
  type TailorDebtEntryKind,
} from '../../shared/api/tailorDebts';
import { errorText, formatDate, formatMinor } from './format';
import { RecordDebtPaymentForm } from './RecordDebtPaymentForm';

const KIND_LABELS: Record<string, string> = {
  TailorCharged: 'Charged',
  TripChargeReturned: 'Given back',
  DebtRecovered: 'Recovered',
  DebtPaid: 'Paid by transfer',
  DebtWaived: 'Waived',
};

function kindChipClass(kind: TailorDebtEntryKind): string {
  if (kind === 'TailorCharged') return 'tf-chip tf-chip-rejected';
  if (kind === 'DebtWaived' || kind === 'TripChargeReturned') return 'tf-chip tf-chip-warning';
  if (kind === 'DebtRecovered' || kind === 'DebtPaid') return 'tf-chip tf-chip-verified';
  return 'tf-chip';
}

function formatSignedMinor(amountMinor: number, currency: string): string {
  const abs = formatMinor(Math.abs(amountMinor), currency);
  return amountMinor > 0 ? `+${abs}` : amountMinor < 0 ? `-${abs}` : abs;
}

/**
 * Displays what a tailor currently owes TailorFit (`GET /api/admin/tailor-debts/{tailorUserId}`),
 * their ledger entries, and an audited Write-off form (`POST .../waive`).
 */
export function TailorDebtPanel({
  tailorUserId,
  onChanged,
}: {
  tailorUserId: string;
  onChanged?: () => void;
}) {
  const [debt, setDebt] = useState<TailorDebt | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [amountNaira, setAmountNaira] = useState('');
  const [reason, setReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setDebt(await fetchAdminTailorDebt(tailorUserId));
    } catch (err) {
      setError(errorText(err, 'Could not load tailor debt.'));
    } finally {
      setLoading(false);
    }
  }, [tailorUserId]);

  useEffect(() => {
    void load();
  }, [load]);

  const parseRequestedMinor = (): { minor: number | null; validationError: string | null } => {
    const raw = amountNaira.trim();
    if (raw === '') return { minor: null, validationError: null };
    const parsed = Number(raw);
    if (!Number.isFinite(parsed) || parsed <= 0) {
      return { minor: null, validationError: 'Enter a positive naira amount, or leave empty to write off all.' };
    }
    const minor = Math.round(parsed * 100);
    if (minor < 1) {
      return { minor: null, validationError: 'Amount must be at least ₦0.01.' };
    }
    if (debt && minor > debt.owedMinor) {
      return {
        minor: null,
        validationError: `Cannot exceed the amount owed (${formatMinor(debt.owedMinor, debt.currency)}).`,
      };
    }
    return { minor, validationError: null };
  };

  const handleReview = () => {
    setNotice(null);
    const trimmedReason = reason.trim();
    if (!trimmedReason) {
      setFormError('A reason is required for the audit log.');
      return;
    }
    if (trimmedReason.length > WAIVE_DEBT_REASON_MAX) {
      setFormError(`Reason must be ${WAIVE_DEBT_REASON_MAX} characters or fewer.`);
      return;
    }
    const { validationError } = parseRequestedMinor();
    if (validationError) {
      setFormError(validationError);
      return;
    }
    setFormError(null);
    setConfirming(true);
  };

  const handleConfirmWaive = async () => {
    if (!debt) return;
    const { minor, validationError } = parseRequestedMinor();
    if (validationError) {
      setFormError(validationError);
      setConfirming(false);
      return;
    }
    setSubmitting(true);
    setFormError(null);
    try {
      const updated = await waiveTailorDebt(tailorUserId, {
        amountMinor: minor,
        reason: reason.trim(),
      });
      setDebt(updated);
      setAmountNaira('');
      setReason('');
      setConfirming(false);
      setNotice(
        minor === null
          ? 'Wrote off the full balance owed.'
          : `Wrote off ${formatMinor(minor, debt.currency)}.`,
      );
      onChanged?.();
    } catch (err) {
      setFormError(errorText(err, 'Could not write off this debt.'));
      setConfirming(false);
    } finally {
      setSubmitting(false);
    }
  };

  const { minor: previewMinor } = parseRequestedMinor();

  return (
    <section className="tf-form-stack" aria-label="Tailor debt">
      <div className="tf-section-head">
        <h4 className="tf-panel-heading">Tailor debt</h4>
        <button className="tf-link-button" type="button" onClick={() => void load()} disabled={loading}>
          Refresh
        </button>
      </div>

      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}

      {loading && !debt ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={32} />
          <p>Loading balance owed…</p>
        </div>
      ) : error || !debt ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'Could not load tailor debt.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <>
          <div className="tf-mini-grid">
            <div className="tf-mini">
              <span>Amount owed</span>
              <strong>{formatMinor(debt.owedMinor, debt.currency)}</strong>
            </div>
            <div className="tf-mini">
              <span>Ledger entries</span>
              <strong>{debt.entries.length}</strong>
            </div>
          </div>

          {debt.entries.length === 0 ? (
            <p className="tf-muted">No debt charges or recoveries recorded for this tailor.</p>
          ) : (
            <div className="tf-table-wrap">
              <table className="tf-table">
                <thead>
                  <tr>
                    <th>Kind</th>
                    <th>Amount</th>
                    <th>Order</th>
                    <th>Details</th>
                    <th>Date</th>
                  </tr>
                </thead>
                <tbody>
                  {debt.entries.map((entry, idx) => (
                    <tr key={`${entry.atUtc}-${entry.kind}-${idx}`}>
                      <td>
                        <span className={kindChipClass(entry.kind)}>
                          {KIND_LABELS[entry.kind] ?? entry.kind}
                        </span>
                      </td>
                      <td>{formatSignedMinor(entry.amountMinor, debt.currency)}</td>
                      <td>
                        {entry.orderId ? (
                          <Link className="tf-table-link tf-mono" to={`/orders/${encodeURIComponent(entry.orderId)}`}>
                            {entry.orderId}
                          </Link>
                        ) : (
                          '—'
                        )}
                      </td>
                      <td>{entry.description || '—'}</td>
                      <td>{formatDate(entry.atUtc)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {debt.owedMinor > 0 && (
            <RecordDebtPaymentForm
              debt={debt}
              onRecorded={(updated, message) => {
                setDebt(updated);
                setNotice(message);
                onChanged?.();
              }}
            />
          )}

          {debt.owedMinor > 0 && (
            <div className="tf-form-stack">
              <div className="tf-mini-heading">Write off debt</div>
              <label className="tf-field">
                <span>Amount in {debt.currency} (optional — leave empty to write off all)</span>
                <input
                  className="tf-input"
                  type="number"
                  step="0.01"
                  min="0.01"
                  max={(debt.owedMinor / 100).toFixed(2)}
                  placeholder={(debt.owedMinor / 100).toFixed(2)}
                  value={amountNaira}
                  disabled={submitting || confirming}
                  onChange={(event) => {
                    setAmountNaira(event.target.value);
                    if (formError) setFormError(null);
                  }}
                />
              </label>

              <label className="tf-field">
                <span>Reason (required, audit-logged)</span>
                <textarea
                  className="tf-textarea"
                  rows={3}
                  maxLength={WAIVE_DEBT_REASON_MAX}
                  placeholder="Explain why this balance is being written off."
                  value={reason}
                  disabled={submitting || confirming}
                  onChange={(event) => {
                    setReason(event.target.value);
                    if (formError) setFormError(null);
                  }}
                />
              </label>
              <div className="tf-field-hint">
                {reason.trim().length}/{WAIVE_DEBT_REASON_MAX} characters
              </div>

              {formError && (
                <p className="tf-form-error" role="alert">
                  {formError}
                </p>
              )}

              {confirming ? (
                <div className="tf-confirm" role="group" aria-label="Confirm debt write-off">
                  <p>
                    Write off{' '}
                    <strong>
                      {previewMinor === null
                        ? `the full ${formatMinor(debt.owedMinor, debt.currency)}`
                        : formatMinor(previewMinor, debt.currency)}
                    </strong>{' '}
                    owed by this tailor? This is recorded in the audit log.
                  </p>
                  <div className="tf-decision-buttons">
                    <button
                      className="tf-button tf-button-danger tf-button-inline"
                      type="button"
                      disabled={submitting}
                      onClick={() => void handleConfirmWaive()}
                    >
                      {submitting ? 'Writing off…' : 'Confirm write-off'}
                    </button>
                    <button
                      className="tf-button tf-button-secondary tf-button-inline"
                      type="button"
                      disabled={submitting}
                      onClick={() => setConfirming(false)}
                    >
                      Back
                    </button>
                  </div>
                </div>
              ) : (
                <div className="tf-decision-buttons">
                  <button
                    className="tf-button tf-button-danger tf-button-inline"
                    type="button"
                    disabled={submitting}
                    onClick={handleReview}
                  >
                    Write off debt
                  </button>
                </div>
              )}
            </div>
          )}
        </>
      )}
    </section>
  );
}
