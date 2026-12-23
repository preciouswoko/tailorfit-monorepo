import { PasswordForm } from '../account/PasswordForm';
import { useAuth } from './AuthContext';

/** All an admin sees until they replace the temporary password they were given. The API enforces the same rule. */
export function TemporaryPasswordPage() {
  const { user, signOut } = useAuth();

  return (
    <main className="tf-auth-main">
      <div className="tf-auth-card">
        <h2>Choose your own password</h2>
        <p className="tf-auth-sub">
          {user?.email} is using a temporary password. Replace it to open the admin portal.
        </p>
        <PasswordForm currentLabel="Temporary password" />
        <button className="tf-link-button" type="button" onClick={() => void signOut()}>
          Sign out
        </button>
      </div>
    </main>
  );
}
