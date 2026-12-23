import { useCallback, useEffect, useRef, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchAuditEntries,
  type AuditEntry,
  type AuditSubjectType,
  type PagedResponse,
} from '../../shared/api/client';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';

const AUDIT_COLUMNS: CsvColumn<AuditEntry>[] = [
  { header: 'Entry ID', value: (e) => e.id },
  { header: 'When (UTC)', value: (e) => e.createdAtUtc },
  { header: 'When (Local)', value: (e) => new Date(e.createdAtUtc).toLocaleString() },
  { header: 'Action', value: (e) => e.action },
  { header: 'Subject Type', value: (e) => e.subjectType },
  { header: 'Subject Email', value: (e) => e.subjectEmail ?? '' },
  { header: 'Subject ID', value: (e) => e.subjectId },
  { header: 'Actor Email', value: (e) => e.actorEmail ?? '' },
  { header: 'Actor ID', value: (e) => e.actorUserId },
  { header: 'Details', value: (e) => e.details ?? '' },
];

const SUBJECT_TYPES: Array<AuditSubjectType | 'All'> = [
  'All',
  'Order',
  'SupportTicket',
  'Tailor',
  'TailorMatchingSettings',
  'Rider',
  'DeliveryTrip',
  'Payout',
  'Refund',
  'FabricInvoice',
  'MeasurementReminder',
  'PremiumSettings',
  'PremiumSubscription',
  'ScanQuota',
  'OnboardingSlide',
  'PopupCampaign',
  'PricingRule',
  'TaxRule',
  'DeliveryTariff',
  'FreeTripGrant',
  'LegalDocument',
  'Guarantor',
  'CustomerKyc',
  'KycConfirmation',
  'Blacklist',
  'User',
];
const ACTIONS = [
  'order.moved_by_admin',
  'support.ticket_resolved',
  'support.ticket_reopened',
  'tailor.verified',
  'tailor.rejected',
  'tailor.admin_upload',
  'tailors.matching_settings_changed',
  'rider.verified',
  'rider.rejected',
  'dispatch.trip_reassigned',
  'pricing.rule_created',
  'pricing.rule_retired',
  'pricing.tax_rule_created',
  'pricing.tax_rule_retired',
  'pricing.delivery_tariff_created',
  'pricing.delivery_tariff_retired',
  'pricing.delivery_settings_changed',
  'pricing.free_trips_granted',
  'pricing.free_trips_revoked',
  'legal.document_published',
  'notification.broadcast',
  'guarantor.verified',
  'guarantor.rejected',
  'customer_kyc.verified',
  'customer_kyc.rejected',
  'kyc_confirmation.uploaded',
  'kyc_confirmation.removed',
  'blacklist.added',
  'blacklist.removed',
  'premium.settings_changed',
  'premium.subscription_synced',
  'scans.quota_granted',
  'content.onboarding_saved',
  'content.onboarding_deleted',
  'content.popup_saved',
  'content.popup_deleted',
  'admin_staff.created',
  'admin_staff.updated',
  'admin_staff.suspended',
  'admin_staff.reactivated',
  'admin_staff.password_reset',
];
const PAGE_SIZE = 20;
const FILTER_DEBOUNCE_MS = 300;

function useDebouncedValue<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}

export function AuditLogPage() {
  const [action, setAction] = useState('');
  const [subjectType, setSubjectType] = useState<AuditSubjectType | 'All'>('All');
  const [subjectId, setSubjectId] = useState('');
  const [page, setPage] = useState(1);

  const debouncedAction = useDebouncedValue(action.trim(), FILTER_DEBOUNCE_MS);
  const debouncedSubjectId = useDebouncedValue(subjectId.trim(), FILTER_DEBOUNCE_MS);

  const [result, setResult] = useState<PagedResponse<AuditEntry> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAuditEntries({
        action: debouncedAction || undefined,
        subjectType: subjectType === 'All' ? undefined : subjectType,
        subjectId: debouncedSubjectId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(err instanceof Error ? err.message : 'Could not load the audit log.');
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [debouncedAction, subjectType, debouncedSubjectId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedAction, debouncedSubjectId]);

  useEffect(() => {
    void load();
  }, [load]);

  const total = result?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchAuditEntries({
          action: debouncedAction || undefined,
          subjectType: subjectType === 'All' ? undefined : subjectType,
          subjectId: debouncedSubjectId || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [debouncedAction, subjectType, debouncedSubjectId]
  );

  return (
    <section className="tf-card">
      <div className="tf-toolbar">
        <label className="tf-field tf-field-inline">
          <span>Action</span>
          <input
            className="tf-input"
            type="search"
            list="tf-audit-actions"
            value={action}
            onChange={(event) => {
              setAction(event.target.value);
            }}
            placeholder="All actions"
          />
          <datalist id="tf-audit-actions">
            {ACTIONS.map((name) => (
              <option key={name} value={name} />
            ))}
          </datalist>
        </label>
        <label className="tf-field tf-field-inline">
          <span>Subject type</span>
          <select
            className="tf-select"
            value={subjectType}
            onChange={(event) => {
              setSubjectType(event.target.value as AuditSubjectType | 'All');
              setPage(1);
            }}
          >
            {SUBJECT_TYPES.map((option) => (
              <option key={option} value={option}>
                {option}
              </option>
            ))}
          </select>
        </label>
        <label className="tf-field tf-field-grow">
          <span>Subject id</span>
          <input
            className="tf-input"
            type="search"
            value={subjectId}
            onChange={(event) => {
              setSubjectId(event.target.value);
            }}
            placeholder="Tailor, rule or document id"
          />
        </label>
        <ExportButtons
          filename="tailorfit-audit-log"
          columns={AUDIT_COLUMNS}
          loadRows={loadAllForExport}
          disabled={loading}
          count={total}
        />
        <span className="tf-pill tf-toolbar-count">{total} entries</span>
      </div>

      <p className="tf-muted tf-audit-note">
        Append-only. Entries record admin decisions and can never be edited or deleted.
      </p>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={40} />
          <p>Loading the audit log…</p>
        </div>
      ) : error ? (
        <div className="tf-inline-state" role="alert">
          <p>{error}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : !result || result.items.length === 0 ? (
        <p className="tf-empty">No audit entries match these filters.</p>
      ) : (
        <div className="tf-table-wrap">
          <table className="tf-table">
            <thead>
              <tr>
                <th>When</th>
                <th>Action</th>
                <th>Subject</th>
                <th>Actor</th>
                <th>Details</th>
              </tr>
            </thead>
            <tbody>
              {result.items.map((entry) => (
                <tr key={entry.id}>
                  <td>{new Date(entry.createdAtUtc).toLocaleString()}</td>
                  <td>
                    <code className="tf-code">{entry.action}</code>
                  </td>
                  <td>
                    <span className="tf-chip">{entry.subjectType}</span>
                    <div
                      className={entry.subjectEmail ? 'tf-muted' : 'tf-muted tf-mono'}
                      title={entry.subjectId}
                    >
                      {entry.subjectEmail ?? entry.subjectId}
                    </div>
                  </td>
                  <td
                    className={entry.actorEmail ? undefined : 'tf-mono'}
                    title={entry.actorUserId}
                  >
                    {entry.actorEmail ?? entry.actorUserId}
                  </td>
                  <td className="tf-details-cell">{entry.details || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div className="tf-pager">
        <button
          className="tf-button tf-button-secondary tf-button-inline"
          type="button"
          disabled={page <= 1 || loading}
          onClick={() => setPage((current) => Math.max(1, current - 1))}
        >
          Previous
        </button>
        <span>
          Page {page} of {lastPage}
        </span>
        <button
          className="tf-button tf-button-secondary tf-button-inline"
          type="button"
          disabled={page >= lastPage || loading}
          onClick={() => setPage((current) => current + 1)}
        >
          Next
        </button>
      </div>
    </section>
  );
}
