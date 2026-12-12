import { useCallback, useEffect, useRef, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  createPricingRule,
  fetchPricingRules,
  PRICING_REASON_MAX,
  PRICING_SCOPES,
  retirePricingRule,
  type PricingRule,
  type PricingScope,
} from '../../shared/api/money';
import { errorText, formatBps, formatDate, formatMinor, parseNaira, parsePercent } from './format';
import { Pager, ReasonAction, useDebouncedValue } from './shared';

const PAGE_SIZE = 20;
/** PricingRuleDraft.MaxServiceFeeBps on the API, as a percentage. */
const SERVICE_FEE_MAX_PERCENT = 20;

type Field = 'commission' | 'riderFee' | 'riderCommission' | 'serviceFee';

/** Which values each scope may set, as PricingRuleDraft.Validate allows on the API. */
const FIELDS_BY_SCOPE: Record<PricingScope, Field[]> = {
  Global: ['commission', 'serviceFee', 'riderFee', 'riderCommission'],
  Customer: ['commission', 'serviceFee', 'riderFee'],
  Tailor: ['commission', 'serviceFee'],
  Rider: ['riderFee', 'riderCommission'],
};

const FIELD_LABELS: Record<Field, string> = {
  commission: "TailorFit's commission on the order price (%)",
  serviceFee: 'Customer service fee (%)',
  riderFee: 'Delivery fee per trip, in naira (customer: fixed fee; rider: pay per trip)',
  riderCommission: "TailorFit's share of each trip fee (%)",
};

function ruleState(rule: PricingRule): { label: string; className: string } {
  if (rule.retiredAtUtc) return { label: 'Retired', className: 'tf-chip tf-chip-rejected' };
  if (new Date(rule.effectiveFromUtc).getTime() > Date.now())
    return { label: 'Scheduled', className: 'tf-chip tf-chip-pending' };
  return { label: 'In force', className: 'tf-chip tf-chip-verified' };
}

type Panel = { kind: 'add' } | { kind: 'rule'; rule: PricingRule } | null;

/**
 * Commission and fee rules (T15a). The most specific rule in force wins: a customer, tailor or rider override, then
 * the newest global rule. Orders keep the values they were priced with, so changes here only affect new checkouts.
 */
export function PricingRules() {
  const [scope, setScope] = useState('All');
  const [subjectUserId, setSubjectUserId] = useState('');
  const debouncedSubjectUserId = useDebouncedValue(subjectUserId.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<PricingRule> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchPricingRules({
        scope: scope === 'All' ? undefined : scope,
        subjectUserId: debouncedSubjectUserId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load pricing rules.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [scope, debouncedSubjectUserId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSubjectUserId]);

  useEffect(() => {
    void load();
  }, [load]);

  const saved = (rule: PricingRule, message: string) => {
    setNotice(message);
    setPanel({ kind: 'rule', rule });
    void load();
  };

  return (
    <div className={`tf-split${panel ? ' has-panel' : ''}`}>
      <div className="tf-card">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Scope</span>
            <select
              className="tf-select"
              value={scope}
              onChange={(event) => {
                setScope(event.target.value);
                setPage(1);
              }}
            >
              <option value="All">All</option>
              {PRICING_SCOPES.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>User id</span>
            <input
              className="tf-input"
              value={subjectUserId}
              onChange={(event) => {
                setSubjectUserId(event.target.value);
              }}
              placeholder="Overrides for one customer, tailor or rider"
            />
          </label>
          <button
            className="tf-button tf-button-inline"
            type="button"
            onClick={() => {
              setPanel({ kind: 'add' });
              setNotice(null);
            }}
          >
            Add rule
          </button>
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} rules</span>
        </div>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading pricing rules…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No pricing rules match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Applies to</th>
                  <th>Commission</th>
                  <th>Service fee</th>
                  <th>Trip fee</th>
                  <th>Trip share</th>
                  <th>From</th>
                  <th>State</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((rule) => {
                  const state = ruleState(rule);
                  return (
                    <tr
                      key={rule.ruleId}
                      className={
                        panel?.kind === 'rule' && panel.rule.ruleId === rule.ruleId ? 'is-selected' : undefined
                      }
                      tabIndex={0}
                      onClick={() => setPanel({ kind: 'rule', rule })}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          setPanel({ kind: 'rule', rule });
                        }
                      }}
                    >
                      <td>
                        <span className="tf-chip">{rule.scope}</span>
                        {rule.subjectUserId && <div className="tf-mono tf-muted">{rule.subjectUserId}</div>}
                      </td>
                      <td>{formatBps(rule.commissionBps)}</td>
                      <td>{formatBps(rule.customerServiceFeeBps)}</td>
                      <td>{formatMinor(rule.riderFeePerLegMinor, rule.currency)}</td>
                      <td>{formatBps(rule.riderCommissionBps)}</td>
                      <td>{formatDate(rule.effectiveFromUtc)}</td>
                      <td>
                        <span className={state.className}>{state.label}</span>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>

      {panel?.kind === 'add' && <AddRulePanel onClose={() => setPanel(null)} onSaved={saved} />}
      {panel?.kind === 'rule' && (
        <RulePanel
          key={`${panel.rule.ruleId}-${panel.rule.retiredAtUtc ?? ''}`}
          rule={panel.rule}
          onClose={() => setPanel(null)}
          onSaved={saved}
        />
      )}
    </div>
  );
}

function RulePanel({
  rule,
  onClose,
  onSaved,
}: {
  rule: PricingRule;
  onClose: () => void;
  onSaved: (rule: PricingRule, message: string) => void;
}) {
  const state = ruleState(rule);
  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Pricing rule">
      <div className="tf-section-head">
        <h3>Pricing rule</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4>{rule.scope}</h4>
        <span className={state.className}>{state.label}</span>
      </div>

      <dl className="tf-detail-list">
        <dt>Rule</dt>
        <dd className="tf-mono">{rule.ruleId}</dd>
        {rule.subjectUserId && (
          <>
            <dt>User</dt>
            <dd className="tf-mono">{rule.subjectUserId}</dd>
          </>
        )}
        <dt>Commission</dt>
        <dd>{formatBps(rule.commissionBps)}</dd>
        <dt>Service fee</dt>
        <dd>{formatBps(rule.customerServiceFeeBps)}</dd>
        <dt>Trip fee</dt>
        <dd>{formatMinor(rule.riderFeePerLegMinor, rule.currency)}</dd>
        <dt>Trip share</dt>
        <dd>{formatBps(rule.riderCommissionBps)}</dd>
        <dt>In force from</dt>
        <dd>{formatDate(rule.effectiveFromUtc)}</dd>
        <dt>Reason</dt>
        <dd>{rule.reason}</dd>
        <dt>Added by</dt>
        <dd className="tf-mono">{rule.createdByUserId}</dd>
        {rule.retiredAtUtc && (
          <>
            <dt>Retired</dt>
            <dd>
              {formatDate(rule.retiredAtUtc)} by <span className="tf-mono">{rule.retiredByUserId}</span>
            </dd>
            <dt>Why</dt>
            <dd>{rule.retiredReason ?? '—'}</dd>
          </>
        )}
      </dl>

      {rule.scope === 'Global' ? (
        <p className="tf-muted">Global rules can't be retired. Add a newer global rule to change the defaults.</p>
      ) : (
        !rule.retiredAtUtc && (
          <ReasonAction
            label="Retire rule"
            danger
            maxLength={PRICING_REASON_MAX}
            confirmText="Retire this override? New checkouts fall back to the global rule. Past orders keep their prices."
            onConfirm={async (reason) => onSaved(await retirePricingRule(rule.ruleId, reason), 'Rule retired.')}
          />
        )
      )}
    </aside>
  );
}

function AddRulePanel({
  onClose,
  onSaved,
}: {
  onClose: () => void;
  onSaved: (rule: PricingRule, message: string) => void;
}) {
  const [scope, setScope] = useState<PricingScope>('Tailor');
  const [subjectUserId, setSubjectUserId] = useState('');
  const [values, setValues] = useState<Record<Field, string>>({
    commission: '',
    serviceFee: '',
    riderFee: '',
    riderCommission: '',
  });
  const [effectiveFrom, setEffectiveFrom] = useState('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const fields = FIELDS_BY_SCOPE[scope];
  const parsed: Record<Field, number | null> = {
    commission: parsePercent(values.commission),
    serviceFee: parsePercent(values.serviceFee, SERVICE_FEE_MAX_PERCENT),
    riderFee: parseNaira(values.riderFee),
    riderCommission: parsePercent(values.riderCommission),
  };
  const invalid = fields.filter((field) => values[field].trim() !== '' && parsed[field] === null);
  const filled = fields.filter((field) => values[field].trim() !== '');
  const needsSubject = scope !== 'Global';
  const canSave =
    !busy &&
    invalid.length === 0 &&
    filled.length > 0 &&
    reason.trim().length > 0 &&
    (!needsSubject || subjectUserId.trim().length > 0);

  const value = (field: Field) => (fields.includes(field) && values[field].trim() !== '' ? parsed[field] : null);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const rule = await createPricingRule({
        scope,
        subjectUserId: needsSubject ? subjectUserId.trim() : null,
        commissionBps: value('commission'),
        customerServiceFeeBps: value('serviceFee'),
        riderFeePerLegMinor: value('riderFee'),
        riderCommissionBps: value('riderCommission'),
        effectiveFromUtc: effectiveFrom ? new Date(effectiveFrom).toISOString() : null,
        reason: reason.trim(),
      });
      onSaved(rule, `${rule.scope} rule added.`);
    } catch (err) {
      setError(errorText(err, 'The rule could not be saved.'));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Add pricing rule">
      <div className="tf-section-head">
        <h3>Add pricing rule</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <label className="tf-field">
        <span>Applies to</span>
        <select
          className="tf-select"
          value={scope}
          onChange={(event) => setScope(event.target.value as PricingScope)}
          disabled={busy}
        >
          <option value="Global">Everyone (global default)</option>
          <option value="Customer">One customer</option>
          <option value="Tailor">One tailor</option>
          <option value="Rider">One rider</option>
        </select>
      </label>

      {needsSubject && (
        <label className="tf-field">
          <span>{scope} user id</span>
          <input
            className="tf-input tf-mono"
            value={subjectUserId}
            onChange={(event) => setSubjectUserId(event.target.value)}
            disabled={busy}
          />
        </label>
      )}

      <p className="tf-field-hint">Fill only what this rule changes. Empty values fall back to the next rule.</p>
      {fields.map((field) => (
        <label className="tf-field" key={field}>
          <span>{FIELD_LABELS[field]}</span>
          <input
            className="tf-input"
            inputMode="decimal"
            value={values[field]}
            onChange={(event) => setValues((current) => ({ ...current, [field]: event.target.value }))}
            disabled={busy}
          />
        </label>
      ))}
      {invalid.length > 0 && (
        <p className="tf-form-error">
          Check {invalid.map((field) => FIELD_LABELS[field].split(' (')[0].toLowerCase()).join(', ')}. Percentages go up
          to 100 (service fee up to {SERVICE_FEE_MAX_PERCENT}), amounts like 1500 or 1500.50.
        </p>
      )}

      <label className="tf-field">
        <span>In force from (empty means now)</span>
        <input
          className="tf-input"
          type="datetime-local"
          value={effectiveFrom}
          onChange={(event) => setEffectiveFrom(event.target.value)}
          disabled={busy}
        />
      </label>

      <label className="tf-field">
        <span>Reason (required)</span>
        <textarea
          className="tf-textarea"
          maxLength={PRICING_REASON_MAX}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
          rows={3}
          disabled={busy}
        />
      </label>
      <div className="tf-field-hint">
        {reason.trim().length}/{PRICING_REASON_MAX} characters
      </div>

      <div className="tf-decision-buttons">
        <button className="tf-button tf-button-inline" type="button" disabled={!canSave} onClick={() => void save()}>
          {busy ? 'Saving…' : 'Save rule'}
        </button>
      </div>
      <p className="tf-muted">New checkouts use it from the start time. Orders already placed keep their prices.</p>

      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
    </aside>
  );
}
