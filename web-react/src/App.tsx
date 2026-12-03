import React, { useState } from 'react';
import { RingTLoader } from './components/RingTLoader';
import { useTailorFitRealtime } from './hooks/useTailorFitRealtime';

export const App: React.FC = () => {
  const [token, setToken] = useState<string | null>(null);
  const [email, setEmail] = useState('admin@tailorfit.app');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const { connected, notifications } = useTailorFitRealtime(token);

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setLoading(true);
    setError(null);
    try {
      const resp = await fetch('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password }),
      });
      if (!resp.ok) throw new Error('Invalid credentials');
      const data = await resp.json();
      if (data.role !== 'Admin') throw new Error('Admin role required');
      setToken(data.token);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign-in failed');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div style={{ minHeight: '100vh', background: 'var(--tf-ivory)' }}>
      <header
        style={{
          background: 'var(--tf-oxblood)',
          color: 'var(--tf-ivory)',
          padding: '14px 24px',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <RingTLoader size={34} variant="dark" />
          <h1 style={{ fontSize: 22, color: 'var(--tf-champagne)' }}>TailorFit Admin &amp; Support</h1>
        </div>
        <span style={{ fontSize: 12, color: 'var(--tf-champagne)' }}>
          {token ? `SignalR: ${connected ? 'Connected' : 'Reconnecting'} · Alerts: ${notifications.length}` : 'Signed Out'}
        </span>
      </header>

      <main style={{ maxWidth: 1080, margin: '28px auto', padding: '0 20px' }}>
        {!token ? (
          <form
            onSubmit={handleLogin}
            style={{
              maxWidth: 400,
              margin: '48px auto',
              background: 'var(--tf-card)',
              border: '1px solid var(--tf-border)',
              borderRadius: 14,
              padding: 24,
              display: 'flex',
              flexDirection: 'column',
              gap: 12,
            }}
          >
            <h2 style={{ color: 'var(--tf-oxblood)' }}>Admin Sign In</h2>
            <input
              type="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="Admin email"
              required
              style={{ padding: 10, borderRadius: 8, border: '1px solid var(--tf-border)' }}
            />
            <input
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder="Password"
              required
              style={{ padding: 10, borderRadius: 8, border: '1px solid var(--tf-border)' }}
            />
            {error && <p style={{ color: '#9B1C1C', fontSize: 13 }}>{error}</p>}
            <button
              type="submit"
              disabled={loading}
              style={{
                padding: '10px 14px',
                borderRadius: 8,
                border: 'none',
                background: 'var(--tf-oxblood)',
                color: 'var(--tf-champagne)',
                fontWeight: 600,
                cursor: 'pointer',
              }}
            >
              {loading ? 'Signing in...' : 'Sign In'}
            </button>
          </form>
        ) : (
          <div
            style={{
              background: 'var(--tf-card)',
              border: '1px solid var(--tf-border)',
              borderRadius: 14,
              padding: 24,
            }}
          >
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <h2 style={{ color: 'var(--tf-oxblood)' }}>Unified Command Center</h2>
              <button
                onClick={() => setToken(null)}
                style={{
                  padding: '6px 12px',
                  borderRadius: 8,
                  border: '1px solid var(--tf-border)',
                  background: 'transparent',
                  cursor: 'pointer',
                }}
              >
                Sign Out
              </button>
            </div>
            <p style={{ fontSize: 14, color: '#6C5A60', marginBottom: 16 }}>
              Authenticated via JWT and connected to SignalR. Expand modules from{' '}
              <code>assets/brand/tailorfit-ecosystem-design.html</code>.
            </p>
            <div style={{ display: 'flex', alignItems: 'center', gap: 14 }}>
              <RingTLoader size={48} variant="light" />
              <span style={{ fontSize: 13 }}>Ring-around-the-T brand loader ready for all portal views.</span>
            </div>
          </div>
        )}
      </main>
    </div>
  );
};
