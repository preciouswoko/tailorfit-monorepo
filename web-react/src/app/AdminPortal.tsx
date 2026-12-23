import { AuthProvider } from '../features/auth/AuthContext';
import { AppRoutes } from './router';

/** Everything behind the admin sign-in. */
export function AdminPortal() {
  return (
    <AuthProvider>
      <AppRoutes />
    </AuthProvider>
  );
}
