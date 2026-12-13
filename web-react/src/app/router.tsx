import { Navigate, Outlet, Route, Routes } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';
import { SignInPage } from '../features/auth/SignInPage';
import { useAuth } from '../features/auth/AuthContext';
import { OverviewPage } from '../features/overview/OverviewPage';
import { UsersPage } from '../features/users/UsersPage';
import { AuditLogPage } from '../features/audit/AuditLogPage';
import { CompliancePage } from '../features/compliance/CompliancePage';
import { BroadcastPage } from '../features/broadcast/BroadcastPage';
import { ContentPage } from '../features/content/ContentPage';
import { PayoutsPage } from '../features/payouts/PayoutsPage';
import { OrdersPage } from '../features/orders/OrdersPage';
import { OrderDetailPage } from '../features/orders/OrderDetailPage';
import { SupportPage } from '../features/support/SupportPage';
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

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/sign-in" element={<SignInPage />} />

      <Route element={<RequireAdmin />}>
        <Route element={<AdminLayout />}>
          <Route path="/overview" element={<OverviewPage />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/compliance" element={<CompliancePage />} />
          <Route path="/audit" element={<AuditLogPage />} />
          <Route path="/orders" element={<OrdersPage />} />
          <Route path="/orders/:orderId" element={<OrderDetailPage />} />
          <Route path="/support" element={<SupportPage />} />
          <Route path="/payouts" element={<PayoutsPage />} />
          <Route path="/broadcast" element={<BroadcastPage />} />
          <Route path="/content" element={<ContentPage />} />
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/overview" replace />} />
    </Routes>
  );
}
