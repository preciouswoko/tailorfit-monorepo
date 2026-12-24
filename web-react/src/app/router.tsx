import { Navigate, Outlet, Route, Routes } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';
import { SignInPage } from '../features/auth/SignInPage';
import { TemporaryPasswordPage } from '../features/auth/TemporaryPasswordPage';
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
import { ReviewsPage } from '../features/reviews/ReviewsPage';
import { AccountPage } from '../features/account/AccountPage';
import { TeamPage } from '../features/team/TeamPage';
import { AdminLayout } from './AdminLayout';

function RequireAdmin() {
  const { status, user } = useAuth();

  if (status === 'restoring') {
    return (
      <div className="tf-auth-restoring">
        <RingTLoader size={64} />
        <p>Checking your session…</p>
      </div>
    );
  }

  if (status === 'signedOut') return <Navigate to="/sign-in" replace />;
  if (user?.mustChangePassword) return <TemporaryPasswordPage />;

  return <Outlet />;
}

function RequirePermission({ anyOf }: { anyOf: string[] }) {
  const { hasPermission } = useAuth();
  if (!anyOf.some(hasPermission)) {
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

          <Route element={<RequirePermission anyOf={['users_kyc']} />}>
            <Route path="/users" element={<UsersPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['compliance', 'users_kyc']} />}>
            <Route path="/compliance" element={<CompliancePage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['compliance']} />}>
            <Route path="/audit" element={<AuditLogPage />} />
            <Route path="/errors" element={<ErrorLogsPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['super_admin']} />}>
            <Route path="/team" element={<TeamPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['orders']} />}>
            <Route path="/orders" element={<OrdersPage />} />
            <Route path="/orders/:orderId" element={<OrderDetailPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['support', 'orders']} />}>
            <Route path="/support" element={<SupportPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['support']} />}>
            <Route path="/reviews" element={<ReviewsPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['finance']} />}>
            <Route path="/payouts" element={<PayoutsPage />} />
          </Route>

          <Route element={<RequirePermission anyOf={['content']} />}>
            <Route path="/broadcast" element={<BroadcastPage />} />
            <Route path="/content" element={<ContentPage />} />
          </Route>
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/overview" replace />} />
    </Routes>
  );
}
