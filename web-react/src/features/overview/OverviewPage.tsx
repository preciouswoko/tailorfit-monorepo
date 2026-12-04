import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import { fetchAdminStats, type AdminStats } from '../../shared/api/client';
import { KYC_CHANGED_EVENT } from '../../shared/events';

interface Kpi {
  label: string;
  value: number;
  note: string;
  tone?: 'dark' | 'danger';
}

export function OverviewPage() {
  const [stats, setStats] = useState<AdminStats | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setStats(await fetchAdminStats());
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load overview counters.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const reload = () => void load();
    window.addEventListener(KYC_CHANGED_EVENT, reload);
    return () => window.removeEventListener(KYC_CHANGED_EVENT, reload);
  }, [load]);

  if (loading) {
    return (
      <div className="tf-state-card" aria-live="polite">
        <RingTLoader size={56} />
        <h2>Loading ecosystem counters…</h2>
        <p>Fetching users and open support tickets.</p>
      </div>
    );
  }

  if (error || !stats) {
    return (
      <div className="tf-state-card" role="alert">
        <h2>Overview unavailable</h2>
        <p>{error ?? 'The stats endpoint returned no data.'}</p>
        <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
          Retry
        </button>
      </div>
    );
  }

  const kpis: Kpi[] = [
    { label: 'Customers', value: stats.usersByRole.customer, note: 'Registered customer accounts' },
    { label: 'Tailors', value: stats.usersByRole.tailor, note: 'Registered tailor accounts' },
    { label: 'Riders', value: stats.usersByRole.rider, note: 'Registered dispatch riders' },
    {
      label: 'Open support tickets',
      value: stats.openTickets,
      note: 'Awaiting an admin resolution',
      tone: 'danger',
    },
    {
      label: 'Pending KYC',
      value: stats.pendingKyc,
      note: 'Tailor profiles awaiting a KYC decision',
      tone: 'dark',
    },
  ];

  return (
    <section>
      <div className="tf-kpi-grid">
        {kpis.map((kpi) => (
          <article
            key={kpi.label}
            className={`tf-card tf-kpi${kpi.tone === 'dark' ? ' tf-card-dark' : ''}`}
          >
            <div className="tf-kpi-label">{kpi.label}</div>
            <div className={`tf-kpi-value${kpi.tone === 'danger' ? ' tf-kpi-danger' : ''}`}>
              {kpi.value.toLocaleString()}
            </div>
            <div className="tf-kpi-note">{kpi.note}</div>
          </article>
        ))}
      </div>

      <div className="tf-overview-grid">
        <article className="tf-card">
          <div className="tf-section-head">
            <h3>Unified command center</h3>
            <span className="tf-pill">Live from the API</span>
          </div>
          <p className="tf-muted">
            Counts come from Identity, Support and Tailors through their public contracts. Overview is
            the first live workspace; the rest of the sidebar arrives in later tasks.
          </p>
          <div className="tf-mini-grid">
            <div className="tf-mini">
              <strong>Users &amp; KYC</strong>
              <span>Live now</span>
            </div>
            <div className="tf-mini">
              <strong>Orders &amp; Logistics</strong>
              <span>Coming soon</span>
            </div>
            <div className="tf-mini">
              <strong>Support &amp; Disputes</strong>
              <span>Coming soon</span>
            </div>
            <div className="tf-mini">
              <strong>Payouts &amp; Refunds</strong>
              <span>Coming soon</span>
            </div>
            <div className="tf-mini">
              <strong>Notifications &amp; Broadcast</strong>
              <span>Coming soon</span>
            </div>
          </div>
        </article>

        <article className="tf-card tf-card-dark tf-pulse-card">
          <RingTLoader size={44} variant="dark" />
          <div>
            <h3>Ecosystem pulse</h3>
            <p>
              {stats.usersByRole.customer + stats.usersByRole.tailor + stats.usersByRole.rider}{' '}
              marketplace accounts · {stats.openTickets} open issue
              {stats.openTickets === 1 ? '' : 's'}
            </p>
          </div>
        </article>
      </div>
    </section>
  );
}
