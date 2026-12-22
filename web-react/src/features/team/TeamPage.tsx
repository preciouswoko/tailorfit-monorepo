import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  createAdminStaff,
  fetchAdminStaff,
  reactivateAdminStaff,
  resetAdminStaffPassword,
  suspendAdminStaff,
  updateAdminStaff,
  type AdminPermissionInfo,
  type AdminStaffMember,
} from '../../shared/api/client';
import { type CsvColumn } from '../../shared/utils/exportData';
import { useAuth } from '../auth/AuthContext';

const TEAM_COLUMNS: CsvColumn<AdminStaffMember>[] = [
  { header: 'User ID', value: (m) => m.userId },
  { header: 'Full Name', value: (m) => m.fullName },
  { header: 'Email', value: (m) => m.email },
  { header: 'Phone Number', value: (m) => m.phoneNumber ?? '' },
  { header: 'Job Title', value: (m) => m.jobTitle ?? '' },
  { header: 'Department', value: (m) => m.department ?? '' },
  { header: 'Super Admin', value: (m) => m.isSuperAdmin },
  { header: 'Permissions', value: (m) => (m.isSuperAdmin ? 'super_admin' : m.permissions.join('; ')) },
  { header: 'Status', value: (m) => (m.isSuspended ? 'Suspended' : 'Active') },
  { header: 'Must Change Password', value: (m) => m.mustChangePassword },
  { header: 'Created (UTC)', value: (m) => m.createdAtUtc },
];

function generateTempPassword(): string {
  const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%';
  const bytes = new Uint8Array(14);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => chars[b % chars.length]).join('');
}

export function TeamPage() {
  const { user: currentUser } = useAuth();
  const [staff, setStaff] = useState<AdminStaffMember[]>([]);
  const [permissionsCatalog, setPermissionsCatalog] = useState<AdminPermissionInfo[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [banner, setBanner] = useState<string | null>(null);

  // Add staff form
  const [showCreate, setShowCreate] = useState(false);
  const [newEmail, setNewEmail] = useState('');
  const [newName, setNewName] = useState('');
  const [newPhone, setNewPhone] = useState('');
  const [newTitle, setNewTitle] = useState('');
  const [newDept, setNewDept] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [newPerms, setNewPerms] = useState<string[]>(['users_kyc', 'support']);
  const [createBusy, setCreateBusy] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);

  // Edit staff state
  const [editing, setEditing] = useState<AdminStaffMember | null>(null);
  const [editName, setEditName] = useState('');
  const [editPhone, setEditPhone] = useState('');
  const [editTitle, setEditTitle] = useState('');
  const [editDept, setEditDept] = useState('');
  const [editPerms, setEditPerms] = useState<string[]>([]);
  const [editBusy, setEditBusy] = useState(false);
  const [editError, setEditError] = useState<string | null>(null);

  // Reset password state
  const [resetTarget, setResetTarget] = useState<AdminStaffMember | null>(null);
  const [resetPasswordValue, setResetPasswordValue] = useState('');
  const [resetBusy, setResetBusy] = useState(false);
  const [resetError, setResetError] = useState<string | null>(null);

  // Per-row busy id
  const [rowBusyId, setRowBusyId] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAdminStaff();
      setStaff(data.items);
      setPermissionsCatalog(data.availablePermissions);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load admin team.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const togglePermission = (current: string[], key: string): string[] => {
    if (key === 'super_admin') {
      return current.includes('super_admin') ? [] : ['super_admin'];
    }
    const withoutSuper = current.filter((p) => p !== 'super_admin');
    if (withoutSuper.includes(key)) {
      return withoutSuper.filter((p) => p !== key);
    }
    return [...withoutSuper, key];
  };

  const openEdit = (member: AdminStaffMember) => {
    setEditing(member);
    setEditName(member.fullName);
    setEditPhone(member.phoneNumber ?? '');
    setEditTitle(member.jobTitle ?? '');
    setEditDept(member.department ?? '');
    setEditPerms(member.isSuperAdmin ? ['super_admin'] : [...member.permissions]);
    setEditError(null);
    setResetTarget(null);
    setShowCreate(false);
  };

  const openReset = (member: AdminStaffMember) => {
    setResetTarget(member);
    setResetPasswordValue(generateTempPassword());
    setResetError(null);
    setEditing(null);
    setShowCreate(false);
  };

  const handleCreate = async (event: FormEvent) => {
    event.preventDefault();
    setCreateError(null);
    if (newPerms.length === 0) {
      setCreateError('Select at least one permission.');
      return;
    }
    setCreateBusy(true);
    try {
      const created = await createAdminStaff({
        email: newEmail.trim(),
        fullName: newName.trim(),
        phoneNumber: newPhone.trim() || null,
        jobTitle: newTitle.trim() || null,
        department: newDept.trim() || null,
        temporaryPassword: newPassword,
        permissions: newPerms,
      });
      setStaff((prev) => [...prev, created]);
      setBanner(`Created admin account for ${created.fullName} (${created.email}). Share their temporary password securely.`);
      setShowCreate(false);
      setNewEmail('');
      setNewName('');
      setNewPhone('');
      setNewTitle('');
      setNewDept('');
      setNewPassword('');
      setNewPerms(['users_kyc', 'support']);
    } catch (err) {
      setCreateError(err instanceof Error ? err.message : 'Could not create admin staff account.');
    } finally {
      setCreateBusy(false);
    }
  };

  const handleUpdate = async (event: FormEvent) => {
    event.preventDefault();
    if (!editing) return;
    setEditError(null);
    if (editPerms.length === 0) {
      setEditError('Select at least one permission.');
      return;
    }
    setEditBusy(true);
    try {
      const updated = await updateAdminStaff(editing.userId, {
        fullName: editName.trim(),
        phoneNumber: editPhone.trim(),
        jobTitle: editTitle.trim(),
        department: editDept.trim(),
        permissions: editPerms,
      });
      setStaff((prev) => prev.map((m) => (m.userId === updated.userId ? updated : m)));
      setBanner(`Updated ${updated.fullName}. If permissions changed, their active sessions were signed out.`);
      setEditing(null);
    } catch (err) {
      setEditError(err instanceof Error ? err.message : 'Could not update staff member.');
    } finally {
      setEditBusy(false);
    }
  };

  const handleResetPassword = async (event: FormEvent) => {
    event.preventDefault();
    if (!resetTarget) return;
    setResetError(null);
    setResetBusy(true);
    try {
      const updated = await resetAdminStaffPassword(resetTarget.userId, {
        temporaryPassword: resetPasswordValue,
      });
      setStaff((prev) => prev.map((m) => (m.userId === updated.userId ? updated : m)));
      setBanner(`Temporary password updated for ${updated.fullName} (${updated.email}). Their previous sessions were signed out.`);
      setResetTarget(null);
      setResetPasswordValue('');
    } catch (err) {
      setResetError(err instanceof Error ? err.message : 'Could not reset password.');
    } finally {
      setResetBusy(false);
    }
  };

  const handleToggleSuspend = async (member: AdminStaffMember) => {
    setRowBusyId(member.userId);
    setError(null);
    setBanner(null);
    try {
      const updated = member.isSuspended
        ? await reactivateAdminStaff(member.userId)
        : await suspendAdminStaff(member.userId);
      setStaff((prev) => prev.map((m) => (m.userId === updated.userId ? updated : m)));
      setBanner(
        updated.isSuspended
          ? `Suspended ${updated.fullName} and revoked all active sessions.`
          : `Reactivated ${updated.fullName}.`
      );
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not update account status.');
    } finally {
      setRowBusyId(null);
    }
  };

  const labelForPerm = (key: string) =>
    permissionsCatalog.find((p) => p.key === key)?.label ?? key;

  return (
    <div className="tf-team-layout">
      <section className="tf-card">
        <div className="tf-toolbar">
          <div>
            <h2 className="tf-panel-heading">Admin staff ({staff.length})</h2>
            <p className="tf-muted tf-account-sub">
              Create staff accounts, assign exact module permissions, or suspend access immediately.
            </p>
          </div>
          <div className="tf-action-row">
            <ExportButtons
              filename="tailorfit-admin-team"
              columns={TEAM_COLUMNS}
              rows={staff}
              disabled={loading}
              count={staff.length}
            />
            <button
              className="tf-button tf-button-inline"
              type="button"
              onClick={() => {
                setShowCreate((open) => !open);
                setEditing(null);
                setResetTarget(null);
                setCreateError(null);
                if (!showCreate && !newPassword) setNewPassword(generateTempPassword());
              }}
            >
              {showCreate ? 'Close form' : '+ Add admin user'}
            </button>
          </div>
        </div>

        {banner && (
          <div className="tf-notice" role="status">
            {banner}
          </div>
        )}

        {error && (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        )}

        {showCreate && (
          <form className="tf-subcard tf-form-stack" onSubmit={(e) => void handleCreate(e)}>
            <h3 className="tf-sub-heading">New admin staff account</h3>
            <div className="tf-form-row-2">
              <label className="tf-field">
                <span>Full name</span>
                <input
                  className="tf-input"
                  type="text"
                  value={newName}
                  onChange={(e) => setNewName(e.target.value)}
                  placeholder="e.g. Chidinma Eze"
                  maxLength={120}
                  required
                />
              </label>
              <label className="tf-field">
                <span>Email address</span>
                <input
                  className="tf-input"
                  type="email"
                  value={newEmail}
                  onChange={(e) => setNewEmail(e.target.value)}
                  placeholder="staff@tailorfit.ng"
                  required
                />
              </label>
            </div>

            <div className="tf-form-row-3">
              <label className="tf-field">
                <span>Phone number (optional)</span>
                <input
                  className="tf-input"
                  type="tel"
                  value={newPhone}
                  onChange={(e) => setNewPhone(e.target.value)}
                  placeholder="+2348012345678"
                />
              </label>
              <label className="tf-field">
                <span>Job title (optional)</span>
                <input
                  className="tf-input"
                  type="text"
                  value={newTitle}
                  onChange={(e) => setNewTitle(e.target.value)}
                  placeholder="e.g. KYC Reviewer"
                  maxLength={100}
                />
              </label>
              <label className="tf-field">
                <span>Department (optional)</span>
                <input
                  className="tf-input"
                  type="text"
                  value={newDept}
                  onChange={(e) => setNewDept(e.target.value)}
                  placeholder="e.g. Operations"
                  maxLength={80}
                />
              </label>
            </div>

            <div className="tf-form-row-password">
              <label className="tf-field tf-field-grow">
                <span>Temporary password</span>
                <input
                  className="tf-input tf-mono"
                  type="text"
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  minLength={8}
                  required
                />
                <span className="tf-field-hint">
                  Copy and send securely — they will be prompted to change it in My Account.
                </span>
              </label>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="button"
                onClick={() => setNewPassword(generateTempPassword())}
              >
                Generate
              </button>
            </div>

            <fieldset className="tf-perm-fieldset">
              <legend className="tf-sub-heading">Permissions (what this admin can access)</legend>
              <div className="tf-perm-grid">
                {permissionsCatalog.map((perm) => {
                  const superSelected = newPerms.includes('super_admin');
                  const checked = perm.key === 'super_admin' ? superSelected : superSelected || newPerms.includes(perm.key);
                  return (
                    <label key={perm.key} className={`tf-perm-option ${checked ? 'is-checked' : ''}`}>
                      <input
                        type="checkbox"
                        checked={checked}
                        disabled={perm.key !== 'super_admin' && superSelected}
                        onChange={() => setNewPerms((curr) => togglePermission(curr, perm.key))}
                      />
                      <div>
                        <div className="tf-perm-label">{perm.label}</div>
                        <div className="tf-muted tf-perm-desc">{perm.description}</div>
                      </div>
                    </label>
                  );
                })}
              </div>
            </fieldset>

            {createError && (
              <p className="tf-form-error" role="alert">
                {createError}
              </p>
            )}

            <div className="tf-action-row">
              <button className="tf-button tf-button-inline" type="submit" disabled={createBusy}>
                {createBusy ? 'Creating…' : 'Create admin account'}
              </button>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="button"
                onClick={() => setShowCreate(false)}
              >
                Cancel
              </button>
            </div>
          </form>
        )}

        {editing && (
          <form className="tf-subcard tf-form-stack" onSubmit={(e) => void handleUpdate(e)}>
            <h3 className="tf-sub-heading">Edit {editing.fullName} ({editing.email})</h3>
            <div className="tf-form-row-2">
              <label className="tf-field">
                <span>Full name</span>
                <input
                  className="tf-input"
                  type="text"
                  value={editName}
                  onChange={(e) => setEditName(e.target.value)}
                  maxLength={120}
                  required
                />
              </label>
              <label className="tf-field">
                <span>Phone number</span>
                <input
                  className="tf-input"
                  type="tel"
                  value={editPhone}
                  onChange={(e) => setEditPhone(e.target.value)}
                  placeholder="+2348012345678"
                />
              </label>
            </div>

            <div className="tf-form-row-2">
              <label className="tf-field">
                <span>Job title</span>
                <input
                  className="tf-input"
                  type="text"
                  value={editTitle}
                  onChange={(e) => setEditTitle(e.target.value)}
                  maxLength={100}
                />
              </label>
              <label className="tf-field">
                <span>Department</span>
                <input
                  className="tf-input"
                  type="text"
                  value={editDept}
                  onChange={(e) => setEditDept(e.target.value)}
                  maxLength={80}
                />
              </label>
            </div>

            <fieldset className="tf-perm-fieldset">
              <legend className="tf-sub-heading">Assigned permissions</legend>
              <div className="tf-perm-grid">
                {permissionsCatalog.map((perm) => {
                  const superSelected = editPerms.includes('super_admin');
                  const checked = perm.key === 'super_admin' ? superSelected : superSelected || editPerms.includes(perm.key);
                  return (
                    <label key={perm.key} className={`tf-perm-option ${checked ? 'is-checked' : ''}`}>
                      <input
                        type="checkbox"
                        checked={checked}
                        disabled={perm.key !== 'super_admin' && superSelected}
                        onChange={() => setEditPerms((curr) => togglePermission(curr, perm.key))}
                      />
                      <div>
                        <div className="tf-perm-label">{perm.label}</div>
                        <div className="tf-muted tf-perm-desc">{perm.description}</div>
                      </div>
                    </label>
                  );
                })}
              </div>
            </fieldset>

            {editError && (
              <p className="tf-form-error" role="alert">
                {editError}
              </p>
            )}

            <div className="tf-action-row">
              <button className="tf-button tf-button-inline" type="submit" disabled={editBusy}>
                {editBusy ? 'Saving…' : 'Save changes'}
              </button>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="button"
                onClick={() => setEditing(null)}
              >
                Cancel
              </button>
            </div>
          </form>
        )}

        {resetTarget && (
          <form className="tf-subcard tf-form-stack" onSubmit={(e) => void handleResetPassword(e)}>
            <h3 className="tf-sub-heading">Reset temporary password for {resetTarget.fullName}</h3>
            <div className="tf-form-row-password">
              <label className="tf-field tf-field-grow">
                <span>New temporary password</span>
                <input
                  className="tf-input tf-mono"
                  type="text"
                  value={resetPasswordValue}
                  onChange={(e) => setResetPasswordValue(e.target.value)}
                  minLength={8}
                  required
                />
              </label>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="button"
                onClick={() => setResetPasswordValue(generateTempPassword())}
              >
                Generate
              </button>
            </div>
            {resetError && (
              <p className="tf-form-error" role="alert">
                {resetError}
              </p>
            )}
            <div className="tf-action-row">
              <button className="tf-button tf-button-inline" type="submit" disabled={resetBusy}>
                {resetBusy ? 'Resetting…' : 'Set temporary password'}
              </button>
              <button
                className="tf-button tf-button-secondary tf-button-inline"
                type="button"
                onClick={() => setResetTarget(null)}
              >
                Cancel
              </button>
            </div>
          </form>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading admin team…</p>
          </div>
        ) : staff.length === 0 ? (
          <p className="tf-empty">No admin accounts found.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Staff member</th>
                  <th>Role &amp; contact</th>
                  <th>Permissions</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {staff.map((member) => {
                  const isSelf = member.userId === currentUser?.userId;
                  return (
                    <tr key={member.userId}>
                      <td>
                        <div className="tf-staff-name">
                          {member.fullName}
                          {isSelf && <span className="tf-chip">You</span>}
                        </div>
                        <div className="tf-muted">{member.email}</div>
                      </td>
                      <td>
                        <div>{member.jobTitle || '—'}</div>
                        <div className="tf-muted">
                          {[member.department, member.phoneNumber].filter(Boolean).join(' · ') || 'No phone/dept set'}
                        </div>
                      </td>
                      <td>
                        <div className="tf-perm-chips">
                          {member.isSuperAdmin ? (
                            <span className="tf-chip tf-chip-super">Super Admin</span>
                          ) : (
                            member.permissions.map((perm) => (
                              <span key={perm} className="tf-chip">
                                {labelForPerm(perm)}
                              </span>
                            ))
                          )}
                        </div>
                      </td>
                      <td>
                        {member.isSuspended ? (
                          <span className="tf-chip tf-chip-danger">Suspended</span>
                        ) : (
                          <span className="tf-chip tf-level-verified">Active</span>
                        )}
                        {member.mustChangePassword && (
                          <div className="tf-muted tf-tiny-note">Temp password</div>
                        )}
                      </td>
                      <td>
                        <div className="tf-action-row">
                          <button
                            className="tf-button tf-button-secondary tf-button-inline"
                            type="button"
                            onClick={() => openEdit(member)}
                          >
                            Edit
                          </button>
                          <button
                            className="tf-button tf-button-secondary tf-button-inline"
                            type="button"
                            onClick={() => openReset(member)}
                          >
                            Reset pw
                          </button>
                          {!isSelf && (
                            <button
                              className="tf-button tf-button-secondary tf-button-inline"
                              type="button"
                              disabled={rowBusyId === member.userId}
                              onClick={() => void handleToggleSuspend(member)}
                            >
                              {rowBusyId === member.userId
                                ? '…'
                                : member.isSuspended
                                  ? 'Reactivate'
                                  : 'Suspend'}
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
