import { useState } from 'react';
import { moveOrder, ORDER_REASON_MAX, type AdminOrderDetail, type OrderStatus } from '../../shared/api/orders';
import { ReasonAction } from '../payouts/shared';
import { statusLabel } from './orderFormat';

/** What a move means for operations, so an admin knows the effect before confirming. */
function describe(detail: AdminOrderDetail, to: OrderStatus): { label: string; effect: string; danger?: boolean } {
  const from = detail.order.status;
  if (to === 'Disputed')
    return { label: 'Open a dispute', effect: 'The order pauses and the tailor advance is held until the dispute is settled.', danger: true };
  if (from === 'Disputed' && to === 'Cancelled')
    return {
      label: 'Settle: cancel and refund',
      effect:
        "The customer gets a refund. If the tailor was late, or finished late and the customer says it isn't finished, the refund is full and the tailor repays what they were paid; check their photo first. Any fabric goes back to the customer.",
      danger: true,
    };
  if (to === 'Cancelled')
    return { label: 'Cancel the order', effect: 'Everything still held in escrow is refunded to the customer, and any trips are cancelled.', danger: true };
  if (from === 'Disputed' && to === 'Completed')
    return { label: 'Settle: complete the order', effect: 'Escrow is released: the tailor is paid the rest of their share and TailorFit keeps its commission.' };
  if (from === 'Disputed' && to === 'Rework')
    return { label: 'Settle: send back for rework', effect: 'The tailor reworks the garment and the order carries on from there.' };
  if (from === 'Disputed')
    return { label: `Settle: resume at ${statusLabel(to)}`, effect: 'The order carries on from where it stopped.' };
  if (from === 'Delivered' && to === 'Rework')
    return { label: 'Send back for rework', effect: 'The garment goes back to the tailor for the changes the customer asked for.' };
  return {
    label: `Record ${statusLabel(to)}`,
    effect: 'Use this only when the step cannot be done in the app, for example a handover without a code.',
  };
}

function tomorrowIsoDate(): string {
  const date = new Date();
  date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

function defaultCompletionDate(existing: string | null): string {
  const tomorrow = tomorrowIsoDate();
  if (existing && existing >= tomorrow) return existing;
  return tomorrow;
}

/** The moves an admin may make now, from the order's transition table. Each needs a reason and is audit-logged. */
export function OrderActions({ detail, onMoved }: { detail: AdminOrderDetail; onMoved: () => void }) {
  const actions = detail.order.nextActions;
  const [target, setTarget] = useState<OrderStatus | ''>('');
  const [completionDate, setCompletionDate] = useState(() => defaultCompletionDate(detail.order.completionDate));
  const [notice, setNotice] = useState<string | null>(null);
  const chosen = target && actions.includes(target) ? target : '';
  const description = chosen ? describe(detail, chosen) : null;
  const needsCompletionDate = chosen === 'TimelineIssued';
  const minDate = tomorrowIsoDate();
  const completionDateValid = !needsCompletionDate || completionDate >= minDate;

  return (
    <div className="tf-card tf-form-stack">
      <h3 className="tf-panel-heading">Admin actions</h3>
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      {actions.length === 0 ? (
        <p className="tf-muted">
          {detail.order.group === 'InProgress'
            ? 'There is nothing an admin can move right now. The customer, tailor or rider takes the next step.'
            : 'This order is finished. Refunds and fabric invoices are still possible from the money section.'}
        </p>
      ) : (
        <>
          <label className="tf-field">
            <span>What do you want to do?</span>
            <select
              className="tf-select"
              value={chosen}
              onChange={(event) => {
                const next = event.target.value as OrderStatus | '';
                setTarget(next);
                if (next === 'TimelineIssued') {
                  setCompletionDate(defaultCompletionDate(detail.order.completionDate));
                }
                setNotice(null);
              }}
            >
              <option value="">Choose an action</option>
              {actions.map((to) => (
                <option key={to} value={to}>
                  {describe(detail, to).label}
                </option>
              ))}
            </select>
          </label>
          {chosen && description && (
            <>
              <p className="tf-muted">{description.effect}</p>
              {needsCompletionDate && (
                <label className="tf-field">
                  <span>Completion date (required, after today)</span>
                  <input
                    className="tf-input"
                    type="date"
                    min={minDate}
                    value={completionDate}
                    onChange={(event) => setCompletionDate(event.target.value)}
                  />
                </label>
              )}
              <ReasonAction
                key={chosen}
                label={description.label}
                danger={description.danger}
                disabled={!completionDateValid}
                maxLength={ORDER_REASON_MAX}
                placeholder="Shown to the customer, tailor and rider, and kept in the audit log."
                confirmText={`${description.label}? ${description.effect}`}
                onConfirm={async (reason) => {
                  await moveOrder(
                    detail.order.orderId,
                    chosen,
                    reason,
                    needsCompletionDate ? completionDate : undefined,
                  );
                  setTarget('');
                  setNotice(`Done: the order is now ${statusLabel(chosen)}. Everyone on it has been told.`);
                  onMoved();
                }}
              />
            </>
          )}
        </>
      )}
    </div>
  );
}
