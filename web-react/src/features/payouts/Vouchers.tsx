import { useCallback, useEffect, useRef, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import { PRICING_REASON_MAX } from '../../shared/api/money';
import {
  createVoucher,
  fetchVouchers,
  stopVoucher,
  VOUCHER_CODE_MAX,
  VOUCHER_CODE_PATTERN,
  VOUCHER_DESCRIPTION_MAX,
  VOUCHER_USES_PER_CUSTOMER_MAX,
  type Voucher,
  type VoucherKind,
} from '../../shared/api/vouchers';
import { errorText, formatBps, formatDate, formatMinor, parseNaira, parsePercent } from './format';
import { Pager, ReasonAction, useDebouncedValue } from './shared';

const PAGE_SIZE = 20;

type Giver = 'All' | 'TailorFit' | 'Tailors';

const FROM_TAILORS: Record<Giver, boolean | undefined> = { All: undefined, TailorFit: false, Tailors: true };

function voucherState(voucher: Voucher): { label: string; className: string } {
  if (voucher.stoppedAtUtc) return { label: 'Stopped', className: 'tf-chip tf-chip-rejected' };
  if (voucher.expiresAtUtc && new Date(voucher.expiresAtUtc).getTime() <= Date.now())
    return { label: 'Ended', className: 'tf-chip tf-chip-rejected' };
  if (voucher.maxUses !== null && voucher.uses >= voucher.maxUses)
    return { label: 'Fully used', className: 'tf-chip tf-chip-rejected' };
  if (new Date(voucher.startsAtUtc).getTime() > Date.now())
    return { label: 'Scheduled', className: 'tf-chip tf-chip-pending' };
  return { label: 'Active', className: 'tf-chip tf-chip-verified' };
}

function voucherValue(voucher: Voucher): string {
  if (voucher.kind === 'Amount') return `${formatMinor(voucher.amountMinor, voucher.currency)} off`;
  const most =
    voucher.maxDiscountMinor === null ? '' : `, up to ${formatMinor(voucher.maxDiscountMinor, voucher.currency)}`;
  return `${formatBps(voucher.percentBps)} off${most}`;
}

function voucherUses(voucher: Voucher): string {
  return voucher.maxUses === null ? `${voucher.uses}` : `${voucher.uses} of ${voucher.maxUses}`;
}

type Panel = { kind: 'add' } | { kind: 'voucher'; voucher: Voucher } | null;

/**
 * Discount codes. TailorFit pays for the ones added here, out of its fee on the order; tailors add and pay for their
 * own in the app, and an admin can stop those too. Terms never change: stop a voucher and add another.
 */
export function Vouchers() {
  const [giver, setGiver] = useState<Giver>('All');
  const [code, setCode] = useState('');
  const debouncedCode = useDebouncedValue(code.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<Voucher> | null>(null);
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
      const data = await fetchVouchers({
        code: debouncedCode || undefined,
        fromTailors: FROM_TAILORS[giver],
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq === requestSeqRef.current) setResult(data);
    } catch (err) {
      if (seq === requestSeqRef.current) setError(errorText(err, 'Could not load vouchers.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [giver, debouncedCode, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedCode]);

  useEffect(() => {
    void load();
  }, [load]);

  const saved = (voucher: Voucher, message: string) => {
    setNotice(message);
    setPanel({ kind: 'voucher', voucher });
    void load();
  };

  return (
    <div className={`tf-split${panel ? ' has-panel' : ''}`}>
      <div className="tf-card">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Given by</span>
            <select
              className="tf-select"
              value={giver}
              onChange={(event) => {
                setGiver(event.target.value as Giver);
                setPage(1);
              }}
            >
              <option value="All">Everyone</option>
              <option value="TailorFit">TailorFit</option>
              <option value="Tailors">Tailors</option>
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>Code</span>
            <input
              className="tf-input"
              value={code}
              onChange={(event) => setCode(event.target.value)}
              placeholder="All or part of a code"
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
            Add voucher
          </button>
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} vouchers</span>
        </div>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading vouchers…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No vouchers match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Code</th>
                  <th>Given by</th>
                  <th>Discount</th>
                  <th>Used</th>
                  <th>Given so far</th>
                  <th>Ends</th>
                  <th>State</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((voucher) => {
                  const state = voucherState(voucher);
                  const open = () => setPanel({ kind: 'voucher', voucher });
                  return (
                    <tr
                      key={voucher.voucherId}
                      className={
                        panel?.kind === 'voucher' && panel.voucher.voucherId === voucher.voucherId
                          ? 'is-selected'
                          : undefined
                      }
                      tabIndex={0}
                      onClick={open}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          open();
                        }
                      }}
                    >
                      <td>
                        <span className="tf-mono">{voucher.code}</span>
                        <div className="tf-muted">{voucher.description}</div>
                      </td>
                      <td>{voucher.tailorId ? 'Tailor' : 'TailorFit'}</td>
                      <td>{voucherValue(voucher)}</td>
                      <td>{voucherUses(voucher)}</td>
                      <td>{formatMinor(voucher.discountGivenMinor, voucher.currency)}</td>
                      <td>{voucher.expiresAtUtc ? formatDate(voucher.expiresAtUtc) : 'No end date'}</td>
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

      {panel?.kind === 'add' && <AddVoucherPanel onClose={() => setPanel(null)} onSaved={saved} />}
      {panel?.kind === 'voucher' && (
        <VoucherPanel
          key={`${panel.voucher.voucherId}-${panel.voucher.stoppedAtUtc ?? ''}`}
          voucher={panel.voucher}
          onClose={() => setPanel(null)}
          onSaved={saved}
        />
      )}
    </div>
  );
}

function VoucherPanel({
  voucher,
  onClose,
  onSaved,
}: {
  voucher: Voucher;
  onClose: () => void;
  onSaved: (voucher: Voucher, message: string) => void;
}) {
  const state = voucherState(voucher);
  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Voucher">
      <div className="tf-section-head">
        <h3>Voucher</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="tf-detail-title">
        <h4 className="tf-mono">{voucher.code}</h4>
        <span className={state.className}>{state.label}</span>
      </div>
      <p>{voucher.description}</p>

      <dl className="tf-detail-list">
        <dt>Discount</dt>
        <dd>{voucherValue(voucher)}</dd>
        <dt>Paid for by</dt>
        <dd>
          {voucher.tailorId ? (
            <>
              Tailor <span className="tf-mono">{voucher.tailorId}</span>
            </>
          ) : (
            'TailorFit'
          )}
        </dd>
        <dt>Lowest garment price</dt>
        <dd>{voucher.minOrderMinor > 0 ? formatMinor(voucher.minOrderMinor, voucher.currency) : 'Any'}</dd>
        <dt>Starts</dt>
        <dd>{formatDate(voucher.startsAtUtc)}</dd>
        <dt>Ends</dt>
        <dd>{voucher.expiresAtUtc ? formatDate(voucher.expiresAtUtc) : 'No end date'}</dd>
        <dt>Used</dt>
        <dd>{voucherUses(voucher)}</dd>
        <dt>Uses per customer</dt>
        <dd>{voucher.maxUsesPerCustomer}</dd>
        <dt>Given so far</dt>
        <dd>{formatMinor(voucher.discountGivenMinor, voucher.currency)}</dd>
        <dt>Shown in the app</dt>
        <dd>{voucher.listed ? 'Yes' : 'No, only to people given the code'}</dd>
        <dt>Reason</dt>
        <dd>{voucher.reason}</dd>
        <dt>Added by</dt>
        <dd>
          <span className="tf-mono">{voucher.createdByUserId}</span>, {formatDate(voucher.createdAtUtc)}
        </dd>
        {voucher.stoppedAtUtc && (
          <>
            <dt>Stopped</dt>
            <dd>
              {formatDate(voucher.stoppedAtUtc)} by <span className="tf-mono">{voucher.stoppedByUserId}</span>
            </dd>
            <dt>Why</dt>
            <dd>{voucher.stopReason ?? '—'}</dd>
          </>
        )}
      </dl>

      {!voucher.stoppedAtUtc && (
        <ReasonAction
          label="Stop voucher"
          danger
          maxLength={PRICING_REASON_MAX}
          confirmText="Stop this voucher for good? Nobody can use it on a new order. Orders already placed keep their discount."
          onConfirm={async (reason) => onSaved(await stopVoucher(voucher.voucherId, reason), 'Voucher stopped.')}
        />
      )}
    </aside>
  );
}

const EMPTY_FORM = {
  code: '',
  description: '',
  value: '',
  maxDiscount: '',
  minOrder: '',
  startsAt: '',
  expiresAt: '',
  maxUses: '',
  maxUsesPerCustomer: '1',
  reason: '',
};

type FormField = keyof typeof EMPTY_FORM;

/** A whole number of at least 1, or null. */
function parseCount(text: string): number | null {
  const value = /^\d{1,9}$/.test(text.trim()) ? Number(text.trim()) : 0;
  return value >= 1 ? value : null;
}

function AddVoucherPanel({
  onClose,
  onSaved,
}: {
  onClose: () => void;
  onSaved: (voucher: Voucher, message: string) => void;
}) {
  const [kind, setKind] = useState<VoucherKind>('Percent');
  const [form, setForm] = useState(EMPTY_FORM);
  const [listed, setListed] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isPercent = kind === 'Percent';
  const value = isPercent ? parsePercent(form.value) : parseNaira(form.value);
  const maxDiscount = parseNaira(form.maxDiscount);
  const minOrder = parseNaira(form.minOrder);
  const maxUses = parseCount(form.maxUses);
  const perCustomer = parseCount(form.maxUsesPerCustomer);

  const problems: string[] = [];
  if (form.code.trim() && !VOUCHER_CODE_PATTERN.test(form.code.trim()))
    problems.push('The code needs 4 to 20 letters, numbers or hyphens.');
  if (form.value.trim() && !value)
    problems.push(isPercent ? 'The percentage must be above 0 and up to 100.' : 'Enter an amount like 5000.');
  if (isPercent && form.maxDiscount.trim() && !maxDiscount)
    problems.push('The most it takes off must be an amount like 5000.');
  if (form.minOrder.trim() && minOrder === null) problems.push('The lowest garment price must be an amount like 20000.');
  if (form.maxUses.trim() && maxUses === null) problems.push('Total uses must be a whole number.');
  if (perCustomer === null || perCustomer > VOUCHER_USES_PER_CUSTOMER_MAX)
    problems.push(`Uses per customer must be 1 to ${VOUCHER_USES_PER_CUSTOMER_MAX}.`);
  if (form.expiresAt && new Date(form.expiresAt).getTime() <= Math.max(Date.now(), new Date(form.startsAt || 0).getTime()))
    problems.push('The end must be in the future and after the start.');

  const canSave =
    !busy &&
    problems.length === 0 &&
    form.code.trim() !== '' &&
    form.description.trim() !== '' &&
    form.value.trim() !== '' &&
    form.reason.trim() !== '';

  const input = (field: FormField) => ({
    value: form[field],
    disabled: busy,
    onChange: (event: { target: { value: string } }) =>
      setForm((current) => ({ ...current, [field]: event.target.value })),
  });

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const voucher = await createVoucher({
        code: form.code.trim().toUpperCase(),
        description: form.description.trim(),
        kind,
        percentBps: isPercent ? value : null,
        amountMinor: isPercent ? null : value,
        maxDiscountMinor: isPercent ? maxDiscount : null,
        minOrderMinor: minOrder,
        startsAtUtc: form.startsAt ? new Date(form.startsAt).toISOString() : null,
        expiresAtUtc: form.expiresAt ? new Date(form.expiresAt).toISOString() : null,
        maxUses,
        maxUsesPerCustomer: perCustomer ?? 1,
        listed,
        reason: form.reason.trim(),
      });
      onSaved(voucher, `Voucher ${voucher.code} added.`);
    } catch (err) {
      setError(errorText(err, 'The voucher could not be saved.'));
      setBusy(false);
    }
  };

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Add voucher">
      <div className="tf-section-head">
        <h3>Add voucher</h3>
        <button className="tf-link-button" type="button" onClick={onClose} disabled={busy}>
          Close
        </button>
      </div>

      <p className="tf-field-hint">
        TailorFit pays for this discount. It never takes off more than TailorFit's fee on the order (commission plus
        service fee), so on small orders customers can get less than the voucher says. Tailors and riders earn the same.
      </p>

      <label className="tf-field">
        <span>Code</span>
        <input className="tf-input tf-mono" maxLength={VOUCHER_CODE_MAX} placeholder="WELCOME10" {...input('code')} />
      </label>
      <label className="tf-field">
        <span>Description (customers see this)</span>
        <input
          className="tf-input"
          maxLength={VOUCHER_DESCRIPTION_MAX}
          placeholder="10% off your first outfit"
          {...input('description')}
        />
      </label>
      <label className="tf-field">
        <span>Type</span>
        <select
          className="tf-select"
          value={kind}
          disabled={busy}
          onChange={(event) => {
            setKind(event.target.value as VoucherKind);
            setForm((current) => ({ ...current, value: '', maxDiscount: '' }));
          }}
        >
          <option value="Percent">Percentage of the garment price</option>
          <option value="Amount">Fixed amount</option>
        </select>
      </label>
      <label className="tf-field">
        <span>{isPercent ? 'Percentage off (%)' : 'Amount off, in naira'}</span>
        <input className="tf-input" inputMode="decimal" {...input('value')} />
      </label>
      {isPercent && (
        <label className="tf-field">
          <span>Most it takes off, in naira (optional)</span>
          <input className="tf-input" inputMode="decimal" {...input('maxDiscount')} />
        </label>
      )}
      <label className="tf-field">
        <span>Lowest garment price, in naira (optional)</span>
        <input className="tf-input" inputMode="decimal" {...input('minOrder')} />
      </label>
      <label className="tf-field">
        <span>Starts (empty means now)</span>
        <input className="tf-input" type="datetime-local" {...input('startsAt')} />
      </label>
      <label className="tf-field">
        <span>Ends (optional)</span>
        <input className="tf-input" type="datetime-local" {...input('expiresAt')} />
      </label>
      <label className="tf-field">
        <span>Total uses (empty means no limit)</span>
        <input className="tf-input" inputMode="numeric" {...input('maxUses')} />
      </label>
      <label className="tf-field">
        <span>Uses per customer</span>
        <input className="tf-input" inputMode="numeric" {...input('maxUsesPerCustomer')} />
      </label>
      <label className="tf-check-row">
        <input
          type="checkbox"
          checked={listed}
          disabled={busy}
          onChange={(event) => setListed(event.target.checked)}
        />
        <span>Show it to every customer in the app</span>
      </label>
      <label className="tf-field">
        <span>Reason (required)</span>
        <textarea className="tf-input" rows={2} maxLength={PRICING_REASON_MAX} {...input('reason')} />
      </label>

      {problems.map((problem) => (
        <p className="tf-form-error" key={problem}>
          {problem}
        </p>
      ))}
      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
      <button className="tf-button" type="button" disabled={!canSave} onClick={() => void save()}>
        {busy ? 'Saving…' : 'Add voucher'}
      </button>
    </aside>
  );
}
