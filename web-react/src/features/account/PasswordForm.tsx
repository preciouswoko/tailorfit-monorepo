import { useState, type FormEvent } from 'react';
import { changeMyPassword } from '../../shared/api/client';
import { useAuth } from '../auth/AuthContext';

/** Changes the signed-in admin's password and keeps this tab signed in. */
export function PasswordForm({ currentLabel = 'Current password' }: { currentLabel?: string }) {
  const { applyFreshAuth } = useAuth();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [passwordBusy, setPasswordBusy] = useState(false);
  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [passwordSuccess, setPasswordSuccess] = useState<string | null>(null);

  const handleChangePassword = async (event: FormEvent) => {
    event.preventDefault();
    setPasswordError(null);
    setPasswordSuccess(null);

    if (newPassword.length < 8) {
      setPasswordError('New password must be at least 8 characters.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setPasswordError('New password and confirmation do not match.');
      return;
    }

    setPasswordBusy(true);
    try {
      const freshAuth = await changeMyPassword({
        currentPassword,
        newPassword,
      });
      await applyFreshAuth(freshAuth);
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      setPasswordSuccess('Password updated. All other active sessions have been signed out.');
    } catch (err) {
      setPasswordError(err instanceof Error ? err.message : 'Could not change your password.');
    } finally {
      setPasswordBusy(false);
    }
  };

  return (
    <form className="tf-form-stack" onSubmit={(e) => void handleChangePassword(e)}>
      <label className="tf-field">
        <span>{currentLabel}</span>
        <input
          className="tf-input"
          type="password"
          value={currentPassword}
          onChange={(e) => setCurrentPassword(e.target.value)}
          autoComplete="current-password"
          required
        />
      </label>

      <label className="tf-field">
        <span>New password</span>
        <input
          className="tf-input"
          type="password"
          value={newPassword}
          onChange={(e) => setNewPassword(e.target.value)}
          autoComplete="new-password"
          minLength={8}
          required
        />
        <span className="tf-field-hint">At least 8 characters.</span>
      </label>

      <label className="tf-field">
        <span>Confirm new password</span>
        <input
          className="tf-input"
          type="password"
          value={confirmPassword}
          onChange={(e) => setConfirmPassword(e.target.value)}
          autoComplete="new-password"
          minLength={8}
          required
        />
      </label>

      {passwordError && (
        <p className="tf-form-error" role="alert">
          {passwordError}
        </p>
      )}
      {passwordSuccess && (
        <div className="tf-notice" role="status">
          {passwordSuccess}
        </div>
      )}

      <div>
        <button className="tf-button tf-button-inline" type="submit" disabled={passwordBusy}>
          {passwordBusy ? 'Updating…' : 'Update password'}
        </button>
      </div>
    </form>
  );
}
