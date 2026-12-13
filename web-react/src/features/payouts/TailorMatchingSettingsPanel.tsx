import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  MATCHING_REASON_MAX,
  MAX_LEAD_MAX,
  MAX_LEAD_MIN,
  MAX_RADIUS_MAX,
  MIN_RESULTS_MAX,
  MIN_RESULTS_MIN,
  START_RADIUS_MAX,
  START_RADIUS_MIN,
  WEIGHT_MAX,
  WEIGHT_MIN,
  fetchTailorMatchingSettings,
  saveTailorMatchingSettings,
  type TailorMatchingSettings,
} from '../../shared/api/tailorMatching';
import { errorText, formatDate } from './format';

/**
 * Largest-remainder rounding so the four displayed weight shares always sum to 100%.
 */
function weightShares(weights: [number, number, number, number]): [number, number, number, number] {
  const sum = weights[0] + weights[1] + weights[2] + weights[3];
  if (sum <= 0) return [0, 0, 0, 0];

  const exact = weights.map((w) => (w * 100) / sum);
  const floored = exact.map((v) => Math.floor(v));
  let remaining = 100 - floored.reduce((acc, v) => acc + v, 0);

  const byRemainder = exact
    .map((v, i) => ({ i, rem: v - floored[i] }))
    .sort((a, b) => b.rem - a.rem || a.i - b.i);

  for (let k = 0; k < remaining; k++) {
    floored[byRemainder[k].i] += 1;
  }
  return [floored[0], floored[1], floored[2], floored[3]];
}

function parseWholeInt(text: string): number | null {
  const trimmed = text.trim();
  if (!/^\d{1,4}$/.test(trimmed)) return null;
  return Number(trimmed);
}

/**
 * Admin tuning for custom-order tailor matching (T30): ranking weights, widening radius bounds, minimum results and
 * lead-time horizon. Every change requires a reason and is audit-logged by the API.
 */
export function TailorMatchingSettingsPanel() {
  const [settings, setSettings] = useState<TailorMatchingSettings | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setSettings(await fetchTailorMatchingSettings());
    } catch (err) {
      setError(errorText(err, 'Could not load the tailor matching settings.'));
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
        <p>Loading tailor matching settings…</p>
      </div>
    );
  }

  if (error || !settings) {
    return (
      <div className="tf-inline-state" role="alert">
        <p>{error ?? 'Could not load the tailor matching settings.'}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
          Retry
        </button>
      </div>
    );
  }

  const currentShares = weightShares([
    settings.distanceWeight,
    settings.ratingWeight,
    settings.priceWeight,
    settings.leadTimeWeight,
  ]);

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
            <h3>Tailor matching</h3>
            <span className="tf-pill">
              {settings.startRadiusKm}–{settings.maxRadiusKm} km
            </span>
          </div>
          <p className="tf-muted">
            Controls how custom-order searches rank verified tailors and when the search radius widens automatically.
            Every change is audit-logged.
          </p>
          <dl className="tf-detail-list">
            <dt>Current shares</dt>
            <dd>
              Distance {currentShares[0]}%, rating {currentShares[1]}%, price band {currentShares[2]}%, lead time{' '}
              {currentShares[3]}%
            </dd>
            <dt>Search radius</dt>
            <dd>
              Starts at {settings.startRadiusKm} km, widens up to {settings.maxRadiusKm} km when fewer than{' '}
              {settings.minResults} tailors qualify
            </dd>
            <dt>Lead time horizon</dt>
            <dd>{settings.maxLeadTimeDays} days</dd>
            <dt>Last change</dt>
            <dd>
              {settings.updatedByUserId ? (
                <>
                  {formatDate(settings.updatedAtUtc)} by <span className="tf-mono">{settings.updatedByUserId}</span>
                </>
              ) : (
                'Defaults, not saved yet'
              )}
            </dd>
          </dl>
          <TailorMatchingForm
            key={`${settings.updatedAtUtc}-${settings.updatedByUserId ?? 'default'}`}
            current={settings}
            onSaved={(next) => {
              const shares = weightShares([
                next.distanceWeight,
                next.ratingWeight,
                next.priceWeight,
                next.leadTimeWeight,
              ]);
              setSettings(next);
              setNotice(
                `Saved. Distance ${shares[0]}%, rating ${shares[1]}%, price band ${shares[2]}%, lead time ${shares[3]}%; ` +
                  `radius ${next.startRadiusKm}–${next.maxRadiusKm} km (min ${next.minResults}, max lead ${next.maxLeadTimeDays} days).`,
              );
            }}
          />
        </article>
      </div>
    </>
  );
}

function TailorMatchingForm({
  current,
  onSaved,
}: {
  current: TailorMatchingSettings;
  onSaved: (next: TailorMatchingSettings) => void;
}) {
  const [distance, setDistance] = useState(String(current.distanceWeight));
  const [rating, setRating] = useState(String(current.ratingWeight));
  const [price, setPrice] = useState(String(current.priceWeight));
  const [leadTime, setLeadTime] = useState(String(current.leadTimeWeight));
  const [startRadius, setStartRadius] = useState(String(current.startRadiusKm));
  const [maxRadius, setMaxRadius] = useState(String(current.maxRadiusKm));
  const [minResults, setMinResults] = useState(String(current.minResults));
  const [maxLeadDays, setMaxLeadDays] = useState(String(current.maxLeadTimeDays));
  const [reason, setReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const wD = parseWholeInt(distance);
  const wR = parseWholeInt(rating);
  const wP = parseWholeInt(price);
  const wL = parseWholeInt(leadTime);
  const startR = parseWholeInt(startRadius);
  const maxR = parseWholeInt(maxRadius);
  const minR = parseWholeInt(minResults);
  const maxLead = parseWholeInt(maxLeadDays);

  const weightInRange = (v: number | null) => v !== null && v >= WEIGHT_MIN && v <= WEIGHT_MAX;
  const weightsValid =
    weightInRange(wD) && weightInRange(wR) && weightInRange(wP) && weightInRange(wL) && wD! + wR! + wP! + wL! > 0;
  const startValid = startR !== null && startR >= START_RADIUS_MIN && startR <= START_RADIUS_MAX;
  const maxRadiusValid = maxR !== null && startR !== null && maxR >= startR && maxR <= MAX_RADIUS_MAX;
  const minResultsValid = minR !== null && minR >= MIN_RESULTS_MIN && minR <= MIN_RESULTS_MAX;
  const maxLeadValid = maxLead !== null && maxLead >= MAX_LEAD_MIN && maxLead <= MAX_LEAD_MAX;
  const trimmedReason = reason.trim();
  const reasonValid = trimmedReason.length > 0 && trimmedReason.length <= MATCHING_REASON_MAX;

  const changed =
    wD !== current.distanceWeight ||
    wR !== current.ratingWeight ||
    wP !== current.priceWeight ||
    wL !== current.leadTimeWeight ||
    startR !== current.startRadiusKm ||
    maxR !== current.maxRadiusKm ||
    minR !== current.minResults ||
    maxLead !== current.maxLeadTimeDays;

  const allValid = weightsValid && startValid && maxRadiusValid && minResultsValid && maxLeadValid && reasonValid;

  const liveShares = weightsValid ? weightShares([wD!, wR!, wP!, wL!]) : null;

  const save = async () => {
    if (!allValid || wD === null || wR === null || wP === null || wL === null) return;
    if (startR === null || maxR === null || minR === null || maxLead === null) return;
    setBusy(true);
    setError(null);
    try {
      const saved = await saveTailorMatchingSettings({
        distanceWeight: wD,
        ratingWeight: wR,
        priceWeight: wP,
        leadTimeWeight: wL,
        startRadiusKm: startR,
        maxRadiusKm: maxR,
        minResults: minR,
        maxLeadTimeDays: maxLead,
        reason: trimmedReason,
      });
      setConfirming(false);
      setReason('');
      onSaved(saved);
    } catch (err) {
      setError(errorText(err, 'Could not save the tailor matching settings.'));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="tf-form-stack">
      <div className="tf-overview-grid">
        <label className="tf-field">
          <span>Distance weight ({WEIGHT_MIN}–{WEIGHT_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={distance}
            disabled={confirming}
            onChange={(event) => setDistance(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Rating weight ({WEIGHT_MIN}–{WEIGHT_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={rating}
            disabled={confirming}
            onChange={(event) => setRating(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Price band weight ({WEIGHT_MIN}–{WEIGHT_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={price}
            disabled={confirming}
            onChange={(event) => setPrice(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Lead time weight ({WEIGHT_MIN}–{WEIGHT_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={leadTime}
            disabled={confirming}
            onChange={(event) => setLeadTime(event.target.value)}
          />
        </label>
      </div>

      {liveShares ? (
        <p className="tf-field-hint" role="status">
          Distance counts for {liveShares[0]}% of the score, rating {liveShares[1]}%, price band {liveShares[2]}%, lead
          time {liveShares[3]}%.
        </p>
      ) : (
        <p className="tf-form-error">
          Enter whole numbers from {WEIGHT_MIN} to {WEIGHT_MAX}, with at least one weight above 0.
        </p>
      )}

      <div className="tf-overview-grid">
        <label className="tf-field">
          <span>Start radius (km, {START_RADIUS_MIN}–{START_RADIUS_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={startRadius}
            disabled={confirming}
            onChange={(event) => setStartRadius(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Max radius (km, start–{MAX_RADIUS_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={maxRadius}
            disabled={confirming}
            onChange={(event) => setMaxRadius(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Minimum results before widening ({MIN_RESULTS_MIN}–{MIN_RESULTS_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={minResults}
            disabled={confirming}
            onChange={(event) => setMinResults(event.target.value)}
          />
        </label>
        <label className="tf-field">
          <span>Max lead time horizon (days, {MAX_LEAD_MIN}–{MAX_LEAD_MAX})</span>
          <input
            className="tf-input"
            inputMode="numeric"
            value={maxLeadDays}
            disabled={confirming}
            onChange={(event) => setMaxLeadDays(event.target.value)}
          />
        </label>
      </div>

      {!startValid && (
        <p className="tf-form-error">
          Start radius must be a whole number from {START_RADIUS_MIN} to {START_RADIUS_MAX} km.
        </p>
      )}
      {startValid && !maxRadiusValid && (
        <p className="tf-form-error">
          Max radius must be between {startR} and {MAX_RADIUS_MAX} km.
        </p>
      )}
      {!minResultsValid && (
        <p className="tf-form-error">
          Minimum results must be a whole number from {MIN_RESULTS_MIN} to {MIN_RESULTS_MAX}.
        </p>
      )}
      {!maxLeadValid && (
        <p className="tf-form-error">
          Max lead time must be a whole number from {MAX_LEAD_MIN} to {MAX_LEAD_MAX} days.
        </p>
      )}

      <label className="tf-field">
        <span>Reason for change (required, max {MATCHING_REASON_MAX} characters)</span>
        <input
          className="tf-input"
          value={reason}
          maxLength={MATCHING_REASON_MAX}
          disabled={confirming}
          placeholder="e.g. Prioritise rating during holiday rush"
          onChange={(event) => setReason(event.target.value)}
        />
      </label>

      {confirming ? (
        <div className="tf-confirm" role="group" aria-label="Confirm tailor matching settings">
          <p>
            Save these matching rules (distance {liveShares?.[0]}%, rating {liveShares?.[1]}%, price {liveShares?.[2]}%,
            lead time {liveShares?.[3]}%; radius {startR}–{maxR} km; min {minR}; max lead {maxLead} days)?
          </p>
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
            disabled={!changed || !allValid}
            onClick={() => {
              setError(null);
              setConfirming(true);
            }}
          >
            Save matching settings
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
