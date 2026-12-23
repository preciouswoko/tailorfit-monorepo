import { useState } from 'react';
import { Link, NavLink, Outlet, useLocation } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';
import { useTailorFitRealtime } from '../hooks/useTailorFitRealtime';
import { useAuth } from '../features/auth/AuthContext';

interface NavItem {
  to: string;
  label: string;
  /** Shown to admins who hold any of these. */
  permissions?: string[];
}

const NAV_GROUPS: { label: string; items: NavItem[] }[] = [
  {
    label: 'Command Center',
    items: [
      { to: '/overview', label: 'Overview' },
      { to: '/users', label: 'Users & KYC', permissions: ['users_kyc'] },
      { to: '/compliance', label: 'Risk & Compliance', permissions: ['compliance', 'users_kyc'] },
      { to: '/audit', label: 'Audit log', permissions: ['compliance'] },
      { to: '/errors', label: 'Error Logs', permissions: ['compliance'] },
      { to: '/team', label: 'Team & Permissions', permissions: ['super_admin'] },
    ],
  },
  {
    label: 'Operations',
    items: [
      { to: '/orders', label: 'Orders & Logistics', permissions: ['orders'] },
      { to: '/support', label: 'Support & Disputes', permissions: ['support', 'orders'] },
      { to: '/payouts', label: 'Escrow, Payouts & Refunds', permissions: ['finance'] },
    ],
  },
  {
    label: 'Communications',
    items: [
      { to: '/broadcast', label: 'Notifications & Broadcast', permissions: ['content'] },
      { to: '/content', label: 'Content & Popups', permissions: ['content'] },
    ],
  },
  {
    label: 'Settings',
    items: [{ to: '/account', label: 'My Account & Password' }],
  },
];

const HEADINGS: Record<string, { title: string; sub: string }> = {
  '/overview': {
    title: 'Operations Overview',
    sub: 'Unified control across customers, tailors, riders and support.',
  },
  '/users': { title: 'Users & KYC', sub: 'Directory, role verification and tailor approvals.' },
  '/compliance': {
    title: 'Risk & Compliance',
    sub: 'Guarantor checks, blacklist and security alerts.',
  },
  '/audit': { title: 'Audit log', sub: 'Every privileged admin decision, newest first.' },
  '/errors': {
    title: 'System Error Logs',
    sub: 'API errors, sign-in failures, worker errors and mobile reports with affected user emails.',
  },
  '/team': {
    title: 'Team & Permissions',
    sub: 'Create admin staff accounts, assign module permissions and manage access.',
  },
  '/orders': {
    title: 'Orders & Logistics',
    sub: 'Every order with its stage, tailor and riders. Open one to settle a dispute, move a trip or refund.',
  },
  '/support': {
    title: 'Support & Disputes',
    sub: 'Tickets from customers, tailors and riders, and orders paused by a dispute.',
  },
  '/payouts': {
    title: 'Escrow, Payouts & Refunds',
    sub: 'Escrow held, tailor and rider payouts, customer refunds, fabric damage invoices and pricing rules.',
  },
  '/broadcast': {
    title: 'Notifications & Broadcast',
    sub: 'Send push, in-app and email messages to any role.',
  },
  '/content': {
    title: 'Content & Popups',
    sub: 'Manage onboarding slides, home scrolling promo banners and targeted in-app popups.',
  },
  '/account': {
    title: 'My Account & Security',
    sub: 'Update your profile details, phone number and administrator password.',
  },
};

export function AdminLayout() {
  const { user, hasPermission, getAccessToken, signOut } = useAuth();
  const { connected, notifications } = useTailorFitRealtime(getAccessToken);
  const location = useLocation();
  const [signingOut, setSigningOut] = useState(false);
  const [theme, setTheme] = useState<'light' | 'dark'>(() =>
    document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light'
  );

  const toggleTheme = () => {
    const next = theme === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.theme = next;
    localStorage.setItem('tf_admin_theme', next);
    setTheme(next);
  };

  const section = `/${location.pathname.split('/')[1] ?? ''}`;
  const heading = HEADINGS[section] ?? HEADINGS['/overview'];

  const visibleGroups = NAV_GROUPS.map((group) => ({
    ...group,
    items: group.items.filter((item) => !item.permissions || item.permissions.some(hasPermission)),
  })).filter((group) => group.items.length > 0);

  const handleSignOut = async () => {
    setSigningOut(true);
    try {
      await signOut();
    } finally {
      setSigningOut(false);
    }
  };

  return (
    <div className="tf-portal">
      <aside className="tf-sidebar">
        <div className="tf-brand">
          <RingTLoader size={40} variant="dark" />
          <div>
            <div className="tf-eyebrow">TailorFit</div>
            <div className="tf-brand-name">Admin &amp; Support</div>
          </div>
        </div>

        <nav className="tf-nav" aria-label="Admin portal">
          {visibleGroups.map((group) => (
            <div key={group.label}>
              <div className="tf-side-label">{group.label}</div>
              {group.items.map((item) => (
                <NavLink
                  key={item.to}
                  to={item.to}
                  className={({ isActive }) => (isActive ? 'tf-nav-link active' : 'tf-nav-link')}
                >
                  {item.label}
                </NavLink>
              ))}
            </div>
          ))}
        </nav>

        <div className="tf-side-user">
          <div className="tf-side-user-label">Signed in as</div>
          <div className="tf-side-user-name">{user?.fullName ?? 'Administrator'}</div>
          <div className="tf-side-user-email">{user?.email}</div>
          {user?.jobTitle && <div className="tf-side-user-email">{user.jobTitle}</div>}
          <div className="tf-side-user-actions">
            <Link className="tf-side-account-link" to="/account">
              My account
            </Link>
            <button className="tf-side-signout" type="button" onClick={() => void handleSignOut()} disabled={signingOut}>
              {signingOut ? 'Signing out…' : 'Sign out'}
            </button>
          </div>
        </div>
      </aside>

      <main className="tf-main">
        <header className="tf-topbar">
          <div>
            <h1 className="tf-title">{heading.title}</h1>
            <p className="tf-sub">{heading.sub}</p>
          </div>

          <div className="tf-top-actions">
            <button
              type="button"
              className="tf-theme-toggle"
              onClick={toggleTheme}
              aria-label={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            >
              <span>{theme === 'dark' ? '☀️' : '🌙'}</span>
              <span>{theme === 'dark' ? 'Light mode' : 'Dark mode'}</span>
            </button>
            <span className={`tf-status ${connected ? 'is-live' : 'is-waiting'}`}>
              <span className="tf-status-dot" />
              {connected ? 'SignalR live' : 'Reconnecting'}
            </span>
            <span className="tf-pill">{notifications.length} alerts</span>
          </div>
        </header>

        <div className="tf-content">
          {user?.mustChangePassword && section !== '/account' && (
            <div className="tf-notice tf-notice-danger tf-temp-pw-banner" role="alert">
              <span>You are signed in with a temporary password. Please set a personal password.</span>
              <Link className="tf-table-link" to="/account">
                Change password
              </Link>
            </div>
          )}
          <Outlet />
        </div>
      </main>
    </div>
  );
}
