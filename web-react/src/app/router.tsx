import { Navigate, Outlet, Route, Routes } from 'react-router-dom';
import { RingTLoader } from '../components/RingTLoader';
import { SignInPage } from '../features/auth/SignInPage';
import { useAuth } from '../features/auth/AuthContext';
import { OverviewPage } from '../features/overview/OverviewPage';
import { PlaceholderPage } from '../features/overview/PlaceholderPage';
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
          <Route path="/users" element={<PlaceholderPage title="Users & KYC" task="T07" />} />
          <Route
            path="/orders"
            element={<PlaceholderPage title="Orders & Logistics" task="T08" />}
          />
          <Route
            path="/support"
            element={<PlaceholderPage title="Support & Disputes" task="T09" />}
          />
          <Route
            path="/payouts"
            element={<PlaceholderPage title="Payouts & Refunds" task="T10" />}
          />
          <Route
            path="/broadcast"
            element={<PlaceholderPage title="Notifications & Broadcast" task="T11" />}
          />
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/overview" replace />} />
    </Routes>
  );
}
