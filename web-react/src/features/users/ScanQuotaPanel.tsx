import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchUserScanQuota,
  grantUserScanQuota,
  setUserMonthlyScanLimit,
  type AdminScanQuota,
} from '../../shared/api/premium';

export function ScanQuotaPanel({ userId }: { userId: string }) {
  const [data, setData] = useState<AdminScanQuota | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [savingLimit, setSavingLimit] = useState(false);
  const [granting, setGranting] = useState(false);

  const [monthlyInput, setMonthlyInput] = useState('');
  const [monthlyReason, setMonthlyReason] = useState('');
  const [extraInput, setExtraInput] = useState('10');
  const [extraReason, setExtraReason] = useState('');

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetchUserScanQuota(userId);
      setData(res);
      setMonthlyInput(String(res.monthlyLimitOverride ?? res.quota.freeScansPerMonth));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load scan quota.');
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleSaveMonthlyLimit = async (event: FormEvent) => {
    event.preventDefault();
    const parsed = Number.parseInt(monthlyInput.trim(), 10);
    if (!Number.isInteger(parsed) || parsed < 0 || parsed > 1000) {
      setError('Monthly scan limit must be a whole number from 0 to 1000.');
      return;
    }
    const reason = monthlyReason.trim() || 'Adjusted monthly scan allowance from Admin portal';
    setSavingLimit(true);
    setError(null);
    setNotice(null);
    try {
      const updated = await setUserMonthlyScanLimit(userId, parsed, reason);
      setData(updated);
      setMonthlyInput(String(updated.monthlyLimitOverride ?? updated.quota.freeScansPerMonth));
      setMonthlyReason('');
      setNotice(`Monthly scan limit updated to ${parsed} scans/month.`);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not update monthly scan limit.');
    } finally {
      setSavingLimit(false);
    }
  };

  const handleResetMonthlyLimit = async () => {
    setSavingLimit(true);
    setError(null);
    setNotice(null);
    try {
      const updated = await setUserMonthlyScanLimit(
        userId,
        null,
        monthlyReason.trim() || 'Restored default monthly scan allowance'
      );
      setData(updated);
      setMonthlyInput(String(updated.quota.freeScansPerMonth));
      setMonthlyReason('');
      setNotice(`Restored default monthly limit (${updated.quota.freeScansPerMonth} scans/month).`);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not reset monthly scan limit.');
    } finally {
      setSavingLimit(false);
    }
  };

  const handleGrantExtra = async (event: FormEvent) => {
    event.preventDefault();
    const parsed = Number.parseInt(extraInput.trim(), 10);
    if (!Number.isInteger(parsed) || parsed < 1 || parsed > 500) {
      setError('Extra scans must be a whole number from 1 to 500.');
      return;
    }
    const reason = extraReason.trim() || 'Extra scans granted from Admin portal';
    setGranting(true);
    setError(null);
    setNotice(null);
    try {
      const updated = await grantUserScanQuota(userId, parsed, reason);
      setData(updated);
      setExtraReason('');
      setNotice(`Added ${parsed} extra ${parsed === 1 ? 'scan' : 'scans'} for this month.`);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not grant extra scans.');
    } finally {
      setGranting(false);
    }
  };

  return (
    <section aria-label="Quick Scan quota">
      <div className="tf-section-head">
        <h4 className="tf-panel-heading">Quick Scan allowance</h4>
        {data?.monthlyLimitOverride != null && <span className="tf-chip">Custom limit</span>}
      </div>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={28} />
          <p>Loading scan allowance…</p>
        </div>
      ) : !data ? (
        <div className="tf-inline-state" role="alert">
          <p>{error ?? 'Scan allowance could not be loaded.'}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : (
        <div className="tf-stack">
          <dl className="tf-detail-list">
            <dt>Monthly base</dt>
            <dd>
              <strong>
                {data.quota.isPremium ? 'Unlimited (Premium)' : `${data.quota.freeScansPerMonth} / month`}
              </strong>
            </dd>
            <dt>Extra this month</dt>
            <dd>{data.quota.extraScansThisMonth}</dd>
            <dt>Used / remaining</dt>
            <dd>
              {data.quota.usedThisMonth} used ·{' '}
              <strong>{data.quota.remaining == null ? 'Unlimited' : `${data.quota.remaining} left`}</strong>
            </dd>
            <dt>Resets</dt>
            <dd>{new Date(data.quota.resetsAtUtc).toLocaleDateString()}</dd>
          </dl>

          {error && (
            <p className="tf-error" role="alert">
              {error}
            </p>
          )}
          {notice && (
            <p className="tf-muted" role="status" style={{ color: 'var(--tf-success, #2e6b3e)' }}>
              {notice}
            </p>
          )}

          <form className="tf-stack" onSubmit={(e) => void handleSaveMonthlyLimit(e)}>
            <div className="tf-mini-heading">Set recurring monthly limit</div>
            <div className="tf-inline-row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <label className="tf-field" style={{ flex: '0 0 110px' }}>
                <span>Scans / month</span>
                <input
                  className="tf-input"
                  type="number"
                  min={0}
                  max={1000}
                  value={monthlyInput}
                  onChange={(e) => setMonthlyInput(e.target.value)}
                  disabled={savingLimit}
                />
              </label>
              <label className="tf-field tf-field-grow">
                <span>Reason</span>
                <input
                  className="tf-input"
                  type="text"
                  maxLength={300}
                  value={monthlyReason}
                  onChange={(e) => setMonthlyReason(e.target.value)}
                  placeholder="e.g. Testing or VIP allowance"
                  disabled={savingLimit}
                />
              </label>
            </div>
            <div className="tf-inline-row" style={{ gap: 8 }}>
              <button className="tf-button tf-button-inline" type="submit" disabled={savingLimit}>
                {savingLimit ? 'Saving…' : 'Save monthly limit'}
              </button>
              {data.monthlyLimitOverride != null && (
                <button
                  className="tf-button tf-button-secondary tf-button-inline"
                  type="button"
                  disabled={savingLimit}
                  onClick={() => void handleResetMonthlyLimit()}
                >
                  Reset to default
                </button>
              )}
            </div>
          </form>

          <form className="tf-stack" onSubmit={(e) => void handleGrantExtra(e)}>
            <div className="tf-mini-heading">Add one-off scans (this month only)</div>
            <div className="tf-inline-row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <label className="tf-field" style={{ flex: '0 0 110px' }}>
                <span>Extra scans</span>
                <input
                  className="tf-input"
                  type="number"
                  min={1}
                  max={500}
                  value={extraInput}
                  onChange={(e) => setExtraInput(e.target.value)}
                  disabled={granting}
                />
              </label>
              <label className="tf-field tf-field-grow">
                <span>Reason</span>
                <input
                  className="tf-input"
                  type="text"
                  maxLength={300}
                  value={extraReason}
                  onChange={(e) => setExtraReason(e.target.value)}
                  placeholder="e.g. Retake compensation"
                  disabled={granting}
                />
              </label>
            </div>
            <div>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="submit"
                disabled={granting}
              >
                {granting ? 'Adding…' : 'Grant extra scans'}
              </button>
            </div>
          </form>

          {data.grants.length > 0 && (
            <div>
              <div className="tf-mini-heading">Grants this month</div>
              <ul className="tf-plain-list">
                {data.grants.map((g) => (
                  <li key={g.id} className="tf-event-row">
                    <div className="tf-inline-row">
                      <strong>+{g.extraScans} scans</strong>
                      <span className="tf-muted">{new Date(g.createdAtUtc).toLocaleDateString()}</span>
                    </div>
                    <div className="tf-muted" style={{ fontSize: 12.5 }}>
                      {g.reason}
                    </div>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
