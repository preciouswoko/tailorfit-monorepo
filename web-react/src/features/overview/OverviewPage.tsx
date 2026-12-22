import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import { fetchAdminStats, type AdminStats } from '../../shared/api/client';
import { fetchSystemErrorSummary, type SystemErrorSummary } from '../../shared/api/errorLogs';
import { KYC_CHANGED_EVENT } from '../../shared/events';

interface Kpi {
  label: string;
  value: number;
  note: string;
  tone?: 'dark' | 'danger';
  to?: string;
}

const WORKSPACES = [
  { title: 'Users & KYC', status: 'Directory, customer, tailor & rider verification', to: '/users' },
  { title: 'Orders & Logistics', status: 'Live tracking, handover & exceptions', to: '/orders' },
  { title: 'Support & Disputes', status: 'Tickets, claims & dispute resolution', to: '/support' },
  { title: 'Escrow, Payouts & Refunds', status: 'Payouts, refunds, invoices & settings', to: '/payouts' },
  { title: 'System Error Logs', status: 'API, mobile & scan errors by affected user', to: '/errors' },
  { title: 'Audit Log', status: 'Append-only record of every admin decision', to: '/audit' },
  { title: 'Notifications & Broadcast', status: 'Targeted announcements & alerts', to: '/broadcast' },
  { title: 'Team & Permissions', status: 'Admin staff accounts & role access', to: '/team' },
];

export function OverviewPage() {
  const [stats, setStats] = useState<AdminStats | null>(null);
  const [errorSummary, setErrorSummary] = useState<SystemErrorSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [adminStats, errSummary] = await Promise.all([
        fetchAdminStats(),
        fetchSystemErrorSummary().catch(() => null),
      ]);
      setStats(adminStats);
      setErrorSummary(errSummary);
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
        <p>Fetching users, open support tickets and system health.</p>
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
    { label: 'Customers', value: stats.usersByRole.customer, note: 'Registered customer accounts', to: '/users' },
    { label: 'Tailors', value: stats.usersByRole.tailor, note: 'Registered tailor accounts', to: '/users' },
    { label: 'Riders', value: stats.usersByRole.rider, note: 'Registered dispatch riders', to: '/users' },
    {
      label: 'Open support tickets',
      value: stats.openTickets,
      note: 'Awaiting an admin resolution',
      tone: stats.openTickets > 0 ? 'danger' : undefined,
      to: '/support',
    },
    {
      label: 'Pending KYC',
      value: stats.pendingKyc,
      note: 'Profiles awaiting a KYC decision',
      tone: 'dark',
      to: '/users',
    },
    ...(errorSummary
      ? [
          {
            label: 'Unresolved errors',
            value: errorSummary.unresolved,
            note: `${errorSummary.affectedUsers24h} affected user${errorSummary.affectedUsers24h === 1 ? '' : 's'} in last 24h`,
            tone: errorSummary.unresolved > 0 ? ('danger' as const) : undefined,
            to: '/errors',
          },
        ]
      : []),
  ];

  return (
    <section>
      <div className="tf-kpi-grid">
        {kpis.map((kpi) => (
          <Link
            key={kpi.label}
            to={kpi.to ?? '/'}
            style={{ textDecoration: 'none' }}
            className={`tf-card tf-kpi tf-kpi-interactive${kpi.tone === 'dark' ? ' tf-card-dark' : ''}`}
          >
            <div className="tf-kpi-label">{kpi.label}</div>
            <div className={`tf-kpi-value${kpi.tone === 'danger' ? ' tf-kpi-danger' : ''}`}>
              {kpi.value.toLocaleString()}
            </div>
            <div className="tf-kpi-note">{kpi.note}</div>
          </Link>
        ))}
      </div>

      <div className="tf-overview-grid">
        <article className="tf-card">
          <div className="tf-section-head">
            <h3>Unified command center</h3>
            <span className="tf-pill">All modules live</span>
          </div>
          <p className="tf-muted">
            Jump straight into any workspace to review queues, manage disputes, inspect error logs, or export CSV &amp;
            JSON reports.
          </p>
          <div className="tf-mini-grid">
            {WORKSPACES.map((ws) => (
              <Link key={ws.to} to={ws.to} className="tf-mini tf-mini-link">
                <strong>{ws.title}</strong>
                <span>{ws.status}</span>
              </Link>
            ))}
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
              {errorSummary ? ` · ${errorSummary.last24Hours} error${errorSummary.last24Hours === 1 ? '' : 's'} (24h)` : ''}
            </p>
          </div>
        </article>
      </div>
    </section>
  );
}
