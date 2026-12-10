import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  CONTROL_REASON_MAX,
  fetchPayoutFreeze,
  fetchTailorAdvance,
  setPayoutFreeze,
  setTailorAdvance,
  type PayoutFreeze,
  type TailorAdvance,
} from '../../shared/api/money';
import { errorText, formatDate } from './format';
import { ReasonAction } from './shared';

/** The incident freeze switch and the tailor's advance percentage. Both changes are audit-logged by the API. */
export function PayoutSettings({ onChanged }: { onChanged: () => void }) {
  const [freeze, setFreeze] = useState<PayoutFreeze | null>(null);
  const [advance, setAdvance] = useState<TailorAdvance | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [f, a] = await Promise.all([fetchPayoutFreeze(), fetchTailorAdvance()]);
      setFreeze(f);
      setAdvance(a);
    } catch (err) {
      setError(errorText(err, 'Could not load payout settings.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  if (loading && !freeze) {
    return (
      <div className="tf-inline-state" aria-live="polite">
        <RingTLoader size={40} />
        <p>Loading payout settings…</p>
      </div>
    );
  }

  if (error || !freeze || !advance) {
    return (
      <div className="tf-inline-state" role="alert">
        <p>{error ?? 'Could not load payout settings.'}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
          Retry
        </button>
      </div>
    );
  }

  return (
    <>
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      <div className="tf-overview-grid">
        <article className="tf-card tf-form-stack">
          <div className="tf-section-head">
            <h3>Payout freeze</h3>
            <span className={freeze.frozen ? 'tf-chip tf-chip-rejected' : 'tf-chip tf-chip-verified'}>
              {freeze.frozen ? 'Frozen' : 'Running'}
            </span>
          </div>
          <p className="tf-muted">
            For incidents. While frozen, no transfer or refund is sent; money stays owed and goes out once you unfreeze.
          </p>
          {freeze.changedAtUtc && (
            <dl className="tf-detail-list">
              <dt>Last change</dt>
              <dd>
                {formatDate(freeze.changedAtUtc)} by <span className="tf-mono">{freeze.changedByUserId}</span>
              </dd>
              <dt>Reason</dt>
              <dd>{freeze.reason ?? '—'}</dd>
            </dl>
          )}
          <ReasonAction
            key={String(freeze.frozen)}
            label={freeze.frozen ? 'Unfreeze payouts' : 'Freeze payouts'}
            danger={!freeze.frozen}
            maxLength={CONTROL_REASON_MAX}
            confirmText={
              freeze.frozen
                ? 'Unfreeze? Every queued payout and refund is sent on the next run.'
                : 'Freeze every payout and refund now? Tailors and riders stop being paid until you unfreeze.'
            }
            onConfirm={async (reason) => {
              const next = await setPayoutFreeze(!freeze.frozen, reason);
              setFreeze(next);
              setNotice(next.frozen ? 'Payouts are frozen.' : 'Payouts are running again.');
              onChanged();
            }}
          />
        </article>

        <article className="tf-card tf-form-stack">
          <div className="tf-section-head">
            <h3>Tailor advance</h3>
            <span className="tf-pill">{advance.percent}%</span>
          </div>
          <p className="tf-muted">
            The part of the tailor's share paid once the fabric is with them. The rest is paid when the customer has the
            garment. 0 turns advances off. Changes apply to advances paid from now on.
          </p>
          {advance.changedAtUtc && (
            <dl className="tf-detail-list">
              <dt>Last change</dt>
              <dd>
                {formatDate(advance.changedAtUtc)} by <span className="tf-mono">{advance.changedByUserId}</span>
              </dd>
            </dl>
          )}
          <AdvanceForm
            current={advance.percent}
            onSaved={(next) => {
              setAdvance(next);
              setNotice(`The tailor advance is now ${next.percent}%.`);
            }}
          />
        </article>
      </div>
    </>
  );
}

function AdvanceForm({ current, onSaved }: { current: number; onSaved: (next: TailorAdvance) => void }) {
  const [percent, setPercent] = useState(String(current));
  const value = /^\d{1,3}$/.test(percent.trim()) ? Number(percent.trim()) : null;
  const valid = value !== null && value >= 0 && value <= 100;

  return (
    <>
      <label className="tf-field">
        <span>Advance (whole percent, 0 to 100)</span>
        <input
          className="tf-input"
          inputMode="numeric"
          value={percent}
          onChange={(event) => setPercent(event.target.value)}
        />
      </label>
      {!valid && <p className="tf-form-error">Enter a whole number from 0 to 100.</p>}
      {valid && value !== current && (
        <ReasonAction
          label="Change advance"
          maxLength={CONTROL_REASON_MAX}
          confirmText={`Pay tailors ${value}% of their share when the fabric arrives, from now on?`}
          onConfirm={async (reason) => onSaved(await setTailorAdvance(value, reason))}
        />
      )}
    </>
  );
}
