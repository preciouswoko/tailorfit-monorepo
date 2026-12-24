import { useState } from 'react';
import { changeFabricReturn, ORDER_REASON_MAX, type FabricReturn } from '../../shared/api/orders';
import { formatDate } from '../payouts/format';
import { ReasonAction } from '../payouts/shared';

function describe(fabric: FabricReturn): string {
  if (fabric.collectedAtUtc) return `A rider collected it ${formatDate(fabric.collectedAtUtc)}.`;
  if (fabric.closedAtUtc) return `Closed by an admin ${formatDate(fabric.closedAtUtc)}.`;
  return `The tailor must hand it to a rider by ${formatDate(fabric.dueAtUtc)}.`;
}

/** The customer's fabric after a cancellation, and what an admin can do when the tailor holds on to it. */
export function FabricReturnCard({
  orderId,
  fabricReturn,
  onChanged,
}: {
  orderId: string;
  fabricReturn: FabricReturn;
  onChanged: () => void;
}) {
  const [notice, setNotice] = useState<string | null>(null);
  const waiting = !fabricReturn.collectedAtUtc && !fabricReturn.closedAtUtc;
  const overdue = waiting && new Date(fabricReturn.dueAtUtc) < new Date();

  const act = async (action: 'PausePayouts' | 'Close', reason: string, done: string) => {
    await changeFabricReturn(orderId, action, reason);
    setNotice(done);
    onChanged();
  };

  return (
    <div className="tf-card tf-form-stack">
      <div className="tf-section-head">
        <h3 className="tf-panel-heading">Customer's fabric going home</h3>
        {overdue && <span className="tf-chip tf-chip-rejected">Overdue</span>}
        {waiting && fabricReturn.payoutsPaused && <span className="tf-chip tf-chip-warning">Tailor's payouts paused</span>}
      </div>
      <p>{describe(fabricReturn)}</p>
      <p className="tf-muted">
        {fabricReturn.photoNeeded ? 'The tailor has not photographed it.' : 'The tailor has photographed it.'}
      </p>
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      {waiting && (
        <div className="tf-overview-grid">
          {!fabricReturn.payoutsPaused && (
            <ReasonAction
              label="Pause payouts"
              danger
              maxLength={ORDER_REASON_MAX}
              placeholder="Sent to the tailor, for example: you have not answered the rider for two days."
              confirmText="Stop all payouts to this tailor until a rider collects the fabric?"
              onConfirm={(reason) => act('PausePayouts', reason, 'The payouts are paused and the tailor has been told.')}
            />
          )}
          <ReasonAction
            label="Close the return"
            maxLength={ORDER_REASON_MAX}
            placeholder="How it was settled, for example: the customer collected the fabric in person."
            confirmText="Close this return? Any pause on the tailor's payouts because of it ends."
            onConfirm={(reason) => act('Close', reason, 'The return is closed.')}
          />
        </div>
      )}
    </div>
  );
}
