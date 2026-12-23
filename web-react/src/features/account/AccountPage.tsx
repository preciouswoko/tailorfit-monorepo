import { useEffect, useState, type FormEvent } from 'react';
import { updateMyProfile } from '../../shared/api/client';
import { useAuth } from '../auth/AuthContext';
import { PasswordForm } from './PasswordForm';

const PERMISSION_LABELS: Record<string, string> = {
  super_admin: 'Super Admin (Full access)',
  users_kyc: 'Users & KYC',
  orders: 'Orders & Logistics',
  support: 'Support & Disputes',
  finance: 'Finance & Payouts',
  content: 'Content & Broadcasts',
  compliance: 'Compliance & Audit',
};

export function AccountPage() {
  const { user, isSuperAdmin, updateUserProfile } = useAuth();

  const [fullName, setFullName] = useState(user?.fullName ?? '');
  const [phoneNumber, setPhoneNumber] = useState(user?.phoneNumber ?? '');
  const [jobTitle, setJobTitle] = useState(user?.jobTitle ?? '');
  const [department, setDepartment] = useState(user?.department ?? '');
  const [profileBusy, setProfileBusy] = useState(false);
  const [profileError, setProfileError] = useState<string | null>(null);
  const [profileSuccess, setProfileSuccess] = useState<string | null>(null);

  useEffect(() => {
    if (!user) return;
    setFullName(user.fullName);
    setPhoneNumber(user.phoneNumber ?? '');
    setJobTitle(user.jobTitle ?? '');
    setDepartment(user.department ?? '');
  }, [user]);

  const handleSaveProfile = async (event: FormEvent) => {
    event.preventDefault();
    setProfileBusy(true);
    setProfileError(null);
    setProfileSuccess(null);

    try {
      const updated = await updateMyProfile({
        fullName: fullName.trim(),
        phoneNumber: phoneNumber.trim(),
        jobTitle: jobTitle.trim(),
        department: department.trim(),
      });
      updateUserProfile(updated);
      setProfileSuccess('Your profile details have been updated.');
    } catch (err) {
      setProfileError(err instanceof Error ? err.message : 'Could not update your profile.');
    } finally {
      setProfileBusy(false);
    }
  };

  const permissions = user?.adminPermissions ?? [];

  return (
    <div className="tf-account-grid">
      <section className="tf-card">
        <h2 className="tf-panel-heading">Profile details</h2>
        <p className="tf-muted tf-account-sub">
          Update your name, international phone number (E.164 format, e.g. +2348012345678), title and department.
        </p>

        <form className="tf-form-stack" onSubmit={(e) => void handleSaveProfile(e)}>
          <label className="tf-field">
            <span>Email address</span>
            <input className="tf-input" type="email" value={user?.email ?? ''} disabled />
          </label>

          <label className="tf-field">
            <span>Full name</span>
            <input
              className="tf-input"
              type="text"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              maxLength={120}
              required
            />
          </label>

          <label className="tf-field">
            <span>Phone number</span>
            <input
              className="tf-input"
              type="tel"
              value={phoneNumber}
              onChange={(e) => setPhoneNumber(e.target.value)}
              placeholder="+2348012345678"
            />
            <span className="tf-field-hint">Use international E.164 format. Leave empty to remove.</span>
          </label>

          <div className="tf-form-row-2">
            <label className="tf-field">
              <span>Job title</span>
              <input
                className="tf-input"
                type="text"
                value={jobTitle}
                onChange={(e) => setJobTitle(e.target.value)}
                placeholder="e.g. Operations Manager"
                maxLength={100}
              />
            </label>

            <label className="tf-field">
              <span>Department</span>
              <input
                className="tf-input"
                type="text"
                value={department}
                onChange={(e) => setDepartment(e.target.value)}
                placeholder="e.g. Operations"
                maxLength={80}
              />
            </label>
          </div>

          {profileError && (
            <p className="tf-form-error" role="alert">
              {profileError}
            </p>
          )}
          {profileSuccess && (
            <div className="tf-notice" role="status">
              {profileSuccess}
            </div>
          )}

          <div>
            <button className="tf-button tf-button-inline" type="submit" disabled={profileBusy}>
              {profileBusy ? 'Saving…' : 'Save profile'}
            </button>
          </div>
        </form>
      </section>

      <section className="tf-card">
        <h2 className="tf-panel-heading">Change password</h2>
        <p className="tf-muted tf-account-sub">
          Changing your password keeps this browser tab signed in and signs out every other device.
        </p>

        <PasswordForm />

        <div className="tf-account-perms">
          <h3 className="tf-sub-heading">Assigned permissions</h3>
          <div className="tf-perm-chips">
            {isSuperAdmin ? (
              <span className="tf-chip tf-chip-super">Super Admin — Full access</span>
            ) : (
              permissions.map((key) => (
                <span key={key} className="tf-chip">
                  {PERMISSION_LABELS[key] ?? key}
                </span>
              ))
            )}
          </div>
        </div>
      </section>
    </div>
  );
}
