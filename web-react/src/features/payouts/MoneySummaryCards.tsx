import { RingTLoader } from '../../components/RingTLoader';
import type { MoneySummary } from '../../shared/api/money';
import { formatWholeNaira } from './format';

interface Props {
  summary: MoneySummary | null;
  loading: boolean;
  error: string | null;
  onRetry: () => void;
}

/** The KPI row on the Payouts & Refunds screen: escrow held, payouts still owed and recent refunds. */
export function MoneySummaryCards({ summary, loading, error, onRetry }: Props) {
  if (loading && !summary) {
    return (
      <div className="tf-inline-state" aria-live="polite">
        <RingTLoader size={40} />
        <p>Loading money totals…</p>
      </div>
    );
  }

  if (error && !summary) {
    return (
      <div className="tf-inline-state" role="alert">
        <p>{error}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={onRetry}>
          Retry
        </button>
      </div>
    );
  }

  if (!summary) return null;

  const attention = summary.heldPayouts + summary.failedPayouts + summary.failedRefunds;

  return (
    <>
      {summary.payoutsFrozen && (
        <div className="tf-notice tf-notice-danger" role="status">
          Payouts and refunds are frozen. Nothing is sent until an admin unfreezes them in Settings.
        </div>
      )}
      <div className="tf-kpi-grid">
        <article className="tf-card tf-kpi tf-card-dark">
          <div className="tf-kpi-label">Escrow held</div>
          <div className="tf-kpi-value tf-kpi-money">{formatWholeNaira(summary.escrowHeldMinor)}</div>
          <div className="tf-kpi-note">
            {summary.ordersHoldingEscrow} {summary.ordersHoldingEscrow === 1 ? 'order' : 'orders'}
          </div>
        </article>
        <article className="tf-card tf-kpi">
          <div className="tf-kpi-label">Pending tailor payouts</div>
          <div className="tf-kpi-value tf-kpi-money">{formatWholeNaira(summary.tailorPayouts.pendingMinor)}</div>
          <div className="tf-kpi-note">{summary.tailorPayouts.pendingCount} not yet paid</div>
        </article>
        <article className="tf-card tf-kpi">
          <div className="tf-kpi-label">Pending rider earnings</div>
          <div className="tf-kpi-value tf-kpi-money">{formatWholeNaira(summary.riderPayouts.pendingMinor)}</div>
          <div className="tf-kpi-note">{summary.riderPayouts.pendingCount} not yet paid</div>
        </article>
        <article className="tf-card tf-kpi">
          <div className="tf-kpi-label">Refunds (30 days)</div>
          <div className="tf-kpi-value tf-kpi-money">{formatWholeNaira(summary.refundedLast30DaysMinor)}</div>
          <div className="tf-kpi-note">
            {summary.refundsLast30Days} refunds · {summary.refundsInFlight} on the way
          </div>
        </article>
        <article className="tf-card tf-kpi">
          <div className="tf-kpi-label">Needs attention</div>
          <div className={`tf-kpi-value${attention > 0 ? ' tf-kpi-danger' : ''}`}>{attention}</div>
          <div className="tf-kpi-note">
            {summary.heldPayouts} held · {summary.failedPayouts} failed payouts · {summary.failedRefunds} failed refunds
          </div>
        </article>
      </div>
    </>
  );
}
