import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  FREE_SCANS_MAX,
  PREMIUM_PRICE_MAX_MINOR,
  PREMIUM_PRICE_MIN_MINOR,
  fetchPremiumSettings,
  savePremiumSettings,
  type PremiumSettings,
} from '../../shared/api/premium';
import { errorText, formatDate, formatMinor, parseNaira } from './format';

/**
 * TailorFit Premium: whether it is on sale, its monthly price, and how many free scans everyone else gets each month.
 * Saving is audit-logged by the API. A new price applies to new subscribers; existing subscribers keep their plan.
 */
export function PremiumSettingsPanel() {
  const [settings, setSettings] = useState<PremiumSettings | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setSettings(await fetchPremiumSettings());
    } catch (err) {
      setError(errorText(err, 'Could not load the Premium settings.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  if (loading && !settings) {
    return (
      <div className="tf-inline-state" aria-live="polite">
        <RingTLoader size={40} />
        <p>Loading Premium settings…</p>
      </div>
    );
  }

  if (error || !settings) {
    return (
      <div className="tf-inline-state" role="alert">
        <p>{error ?? 'Could not load the Premium settings.'}</p>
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
            <h3>TailorFit Premium</h3>
            <span className={settings.enabled ? 'tf-chip tf-chip-verified' : 'tf-chip tf-chip-pending'}>
              {settings.enabled ? 'On sale' : 'Off'}
            </span>
          </div>
          <p className="tf-muted">
            Premium customers get unlimited body scans for a monthly fee paid through Paystack. Everyone else gets the free
            scans below each calendar month. A new price applies to new subscribers; current subscribers keep the price they
            joined at.
          </p>
          <dl className="tf-detail-list">
            <dt>Monthly price</dt>
            <dd>{formatMinor(settings.priceMinor, settings.currency)}</dd>
            <dt>Free scans per month</dt>
            <dd>{settings.freeScansPerMonth}</dd>
            <dt>Last change</dt>
            <dd>
              {formatDate(settings.updatedAtUtc)}
              {settings.updatedByUserId && (
                <>
                  {' '}
                  by <span className="tf-mono">{settings.updatedByUserId}</span>
                </>
              )}
            </dd>
          </dl>
          <PremiumForm
            key={settings.updatedAtUtc}
            current={settings}
            onSaved={(next) => {
              setSettings(next);
              setNotice(
                `Saved. Premium is ${next.enabled ? 'on sale' : 'off'} at ${formatMinor(next.priceMinor, next.currency)} a month, ` +
                  `with ${next.freeScansPerMonth} free scans a month.`,
              );
            }}
          />
        </article>
      </div>
    </>
  );
}

function PremiumForm({ current, onSaved }: { current: PremiumSettings; onSaved: (next: PremiumSettings) => void }) {
  const [enabled, setEnabled] = useState(current.enabled);
  const [price, setPrice] = useState(String(current.priceMinor / 100));
  const [scans, setScans] = useState(String(current.freeScansPerMonth));
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const priceMinor = parseNaira(price);
  const priceValid = priceMinor !== null && priceMinor >= PREMIUM_PRICE_MIN_MINOR && priceMinor <= PREMIUM_PRICE_MAX_MINOR;
  const scanCount = /^\d{1,3}$/.test(scans.trim()) ? Number(scans.trim()) : null;
  const scansValid = scanCount !== null && scanCount <= FREE_SCANS_MAX;
  const changed =
    enabled !== current.enabled || priceMinor !== current.priceMinor || scanCount !== current.freeScansPerMonth;

  const save = async () => {
    if (!priceValid || !scansValid || priceMinor === null || scanCount === null) return;
    setBusy(true);
    setError(null);
    try {
      onSaved(await savePremiumSettings({ enabled, priceMinor, currency: 'NGN', freeScansPerMonth: scanCount }));
    } catch (err) {
      setError(errorText(err, 'Could not save the Premium settings.'));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  const summary = [
    enabled !== current.enabled && (enabled ? 'put Premium on sale' : 'take Premium off sale (current subscribers keep it)'),
    priceMinor !== current.priceMinor && priceValid && `charge new subscribers ${formatMinor(priceMinor)} a month`,
    scanCount !== current.freeScansPerMonth && scansValid && `give everyone ${scanCount} free scans a month`,
  ].filter(Boolean);

  return (
    <div className="tf-form-stack">
      <label className="tf-check-row">
        <input
          type="checkbox"
          checked={enabled}
          disabled={confirming}
          onChange={(event) => setEnabled(event.target.checked)}
        />
        <span>Premium is on sale</span>
      </label>
      <label className="tf-field">
        <span>Monthly price (₦, from ₦100 to ₦1,000,000)</span>
        <input
          className="tf-input"
          inputMode="decimal"
          value={price}
          disabled={confirming}
          onChange={(event) => setPrice(event.target.value)}
        />
      </label>
      {!priceValid && <p className="tf-form-error">Enter a price from ₦100 to ₦1,000,000.</p>}
      <label className="tf-field">
        <span>Free scans per month for customers without Premium (0 to {FREE_SCANS_MAX})</span>
        <input
          className="tf-input"
          inputMode="numeric"
          value={scans}
          disabled={confirming}
          onChange={(event) => setScans(event.target.value)}
        />
      </label>
      {!scansValid && <p className="tf-form-error">Enter a whole number from 0 to {FREE_SCANS_MAX}.</p>}

      {confirming ? (
        <div className="tf-confirm" role="group" aria-label="Confirm Premium settings">
          <p>Save and {summary.join(', ')}?</p>
          <div className="tf-decision-buttons">
            <button className="tf-button tf-button-inline" type="button" disabled={busy} onClick={() => void save()}>
              {busy ? 'Saving…' : 'Confirm save'}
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
            disabled={!changed || !priceValid || !scansValid}
            onClick={() => {
              setError(null);
              setConfirming(true);
            }}
          >
            Save Premium settings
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
