import { Navigate, Outlet, Route, Routes } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';
import { SignInPage } from '../features/auth/SignInPage';
import { useAuth } from '../features/auth/AuthContext';
import { OverviewPage } from '../features/overview/OverviewPage';
import { UsersPage } from '../features/users/UsersPage';
import { AuditLogPage } from '../features/audit/AuditLogPage';
import { ErrorLogsPage } from '../features/audit/ErrorLogsPage';
import { CompliancePage } from '../features/compliance/CompliancePage';
import { BroadcastPage } from '../features/broadcast/BroadcastPage';
import { ContentPage } from '../features/content/ContentPage';
import { PayoutsPage } from '../features/payouts/PayoutsPage';
import { OrdersPage } from '../features/orders/OrdersPage';
import { OrderDetailPage } from '../features/orders/OrderDetailPage';
import { SupportPage } from '../features/support/SupportPage';
import { AccountPage } from '../features/account/AccountPage';
import { TeamPage } from '../features/team/TeamPage';
import { AdminLayout } from './AdminLayout';

function RequireAdmin() {
  const { status } = useAuth();

  if (status === 'restoring') {
    return (
      <div className="tf-auth-restoring">
        <RingTLoader size={64} />
        <p>Checking your session…</p>
      </div>
    );
  }

  if (status === 'signedOut') return <Navigate to="/sign-in" replace />;

  return <Outlet />;
}

function RequirePermission({ permission }: { permission: string }) {
  const { hasPermission } = useAuth();
  if (!hasPermission(permission)) {
    return (
      <section className="tf-card">
        <h2 className="tf-panel-heading">Access restricted</h2>
        <p className="tf-muted">
          Your admin account does not have permission to open this section. Contact a TailorFit Super Admin if you need access.
        </p>
      </section>
    );
  }
  return <Outlet />;
}

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/sign-in" element={<SignInPage />} />

      <Route element={<RequireAdmin />}>
        <Route element={<AdminLayout />}>
          <Route path="/overview" element={<OverviewPage />} />
          <Route path="/account" element={<AccountPage />} />

          <Route element={<RequirePermission permission="users_kyc" />}>
            <Route path="/users" element={<UsersPage />} />
          </Route>

          <Route element={<RequirePermission permission="compliance" />}>
            <Route path="/compliance" element={<CompliancePage />} />
            <Route path="/audit" element={<AuditLogPage />} />
            <Route path="/errors" element={<ErrorLogsPage />} />
          </Route>

          <Route element={<RequirePermission permission="super_admin" />}>
            <Route path="/team" element={<TeamPage />} />
          </Route>

          <Route element={<RequirePermission permission="orders" />}>
            <Route path="/orders" element={<OrdersPage />} />
            <Route path="/orders/:orderId" element={<OrderDetailPage />} />
          </Route>

          <Route element={<RequirePermission permission="support" />}>
            <Route path="/support" element={<SupportPage />} />
          </Route>

          <Route element={<RequirePermission permission="finance" />}>
            <Route path="/payouts" element={<PayoutsPage />} />
          </Route>

          <Route element={<RequirePermission permission="content" />}>
            <Route path="/broadcast" element={<BroadcastPage />} />
            <Route path="/content" element={<ContentPage />} />
          </Route>
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/overview" replace />} />
    </Routes>
  );
}
