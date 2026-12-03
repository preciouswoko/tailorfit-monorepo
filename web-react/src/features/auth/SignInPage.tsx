import { useState, type FormEvent } from 'react';
import { Navigate } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import { ApiError } from '../../shared/api/client';
import { useAuth } from './AuthContext';

export function SignInPage() {
  const { status, notice, signIn } = useAuth();
  const [email, setEmail] = useState('admin@tailorfit.app');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (status === 'restoring') {
    return (
      <div className="tf-auth-restoring">
        <RingTLoader size={64} />
        <p>Restoring your session…</p>
      </div>
    );
  }

  if (status === 'signedIn') return <Navigate to="/overview" replace />;

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);

    try {
      await signIn(email.trim(), password);
    } catch (err) {
      setError(
        err instanceof ApiError && err.status === 401
          ? 'Invalid email or password.'
          : err instanceof Error
            ? err.message
            : 'Sign-in failed. Try again.'
      );
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="tf-auth-shell">
      <aside className="tf-auth-aside">
        <div className="tf-auth-brand">
          <RingTLoader size={54} variant="dark" />
          <div>
            <div className="tf-eyebrow">TailorFit</div>
            <div className="tf-auth-brand-name">Admin &amp; Support</div>
          </div>
        </div>

        <div className="tf-auth-pitch">
          <p className="tf-side-label">Command Center</p>
          <h1>One view across customers, tailors, riders and support.</h1>
          <p>
            Sign in with an administrator account to see live ecosystem counters and manage the
            marketplace.
          </p>
        </div>

        <p className="tf-auth-foot">Oxblood · Ivory · Champagne</p>
      </aside>

      <main className="tf-auth-main">
        <form className="tf-auth-card" onSubmit={handleSubmit}>
          <h2>Administrator sign in</h2>
          <p className="tf-auth-sub">This portal is limited to TailorFit administrators.</p>

          {notice && (
            <div className="tf-notice" role="alert">
              {notice}
            </div>
          )}

          <label className="tf-field">
            <span>Email</span>
            <input
              className="tf-input"
              type="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              placeholder="admin@tailorfit.app"
              autoComplete="username"
              required
            />
          </label>

          <label className="tf-field">
            <span>Password</span>
            <input
              className="tf-input"
              type="password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              placeholder="Your password"
              autoComplete="current-password"
              required
            />
          </label>

          {error && (
            <p className="tf-form-error" role="alert">
              {error}
            </p>
          )}

          <button className="tf-button" type="submit" disabled={busy}>
            {busy ? 'Signing in…' : 'Sign in'}
          </button>

          <p className="tf-auth-hint">Use your TailorFit operations account. Contact Precious if you need access.</p>
        </form>
      </main>
    </div>
  );
}
