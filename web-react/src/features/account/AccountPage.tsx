import { useEffect, useState, type FormEvent } from 'react';
import {
  fetchMe,
  removeMyProfilePhoto,
  requestMyProfilePhotoUpload,
  updateMyProfile,
  uploadPresignedFile,
} from '../../shared/api/client';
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
  const [photoBusy, setPhotoBusy] = useState(false);
  const [profileError, setProfileError] = useState<string | null>(null);
  const [profileSuccess, setProfileSuccess] = useState<string | null>(null);

  const handlePhotoUpload = async (file: File | undefined) => {
    if (!file) return;
    setPhotoBusy(true);
    setProfileError(null);
    setProfileSuccess(null);
    try {
      const slot = await requestMyProfilePhotoUpload(file.type);
      try {
        await uploadPresignedFile(slot.uploadUrl, file);
      } catch (err) {
        // The account already points at the photo that never arrived.
        await removeMyProfilePhoto().then(updateUserProfile, () => undefined);
        throw err;
      }
      const refreshed = await fetchMe();
      updateUserProfile(refreshed);
      setProfileSuccess('Your profile picture has been updated.');
    } catch (err) {
      setProfileError(err instanceof Error ? err.message : 'Could not upload your profile picture.');
    } finally {
      setPhotoBusy(false);
    }
  };

  const handleRemovePhoto = async () => {
    setPhotoBusy(true);
    setProfileError(null);
    setProfileSuccess(null);
    try {
      const updated = await removeMyProfilePhoto();
      updateUserProfile(updated);
      setProfileSuccess('Your profile picture has been removed.');
    } catch (err) {
      setProfileError(err instanceof Error ? err.message : 'Could not remove your profile picture.');
    } finally {
      setPhotoBusy(false);
    }
  };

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
          Update your photo, name, international phone number (E.164 format, e.g. +2348012345678), title and department.
        </p>

        <div style={{ display: 'flex', alignItems: 'center', gap: 16, marginBottom: 18 }}>
          {user?.profilePhotoUrl ? (
            <img
              src={user.profilePhotoUrl}
              alt={user.fullName}
              style={{
                width: 68,
                height: 68,
                borderRadius: '50%',
                objectFit: 'cover',
                border: '1px solid var(--tf-border)',
              }}
            />
          ) : (
            <div
              aria-hidden="true"
              style={{
                width: 68,
                height: 68,
                borderRadius: '50%',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                fontWeight: 600,
                fontSize: 22,
                background: 'var(--tf-oxblood)',
                color: 'var(--tf-champagne)',
              }}
            >
              {(user?.fullName || user?.email || 'TF').trim().slice(0, 2).toUpperCase()}
            </div>
          )}
          <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
            <div style={{ display: 'flex', gap: 10, alignItems: 'center', flexWrap: 'wrap' }}>
              <label className="tf-button tf-button-secondary tf-button-inline" style={{ cursor: photoBusy ? 'wait' : 'pointer' }}>
                {photoBusy ? 'Uploading…' : user?.profilePhotoUrl ? 'Change photo' : 'Upload photo'}
                <input
                  type="file"
                  accept="image/jpeg,image/png,image/webp"
                  disabled={photoBusy}
                  style={{ display: 'none' }}
                  onChange={(e) => {
                    void handlePhotoUpload(e.target.files?.[0]);
                    e.target.value = '';
                  }}
                />
              </label>
              {user?.profilePhotoUrl && (
                <button
                  type="button"
                  className="tf-link-button"
                  disabled={photoBusy}
                  onClick={() => void handleRemovePhoto()}
                >
                  Remove photo
                </button>
              )}
            </div>
            <span className="tf-field-hint">
              JPEG, PNG, or WebP.
              {typeof user?.profileUpdateCount === 'number' && ` Profile updates: ${user.profileUpdateCount}.`}
            </span>
          </div>
        </div>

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
