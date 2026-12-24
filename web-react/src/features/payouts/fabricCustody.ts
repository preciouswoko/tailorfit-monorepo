import {
  INVOICEABLE_ORDER_STATUSES,
  type FabricCustody,
  type FabricInvoice,
  type LiableParty,
} from '../../shared/api/fabricInvoices';

/** Someone who held the fabric, and whether the API would accept an invoice to them. */
export interface LiableCandidate {
  key: string;
  party: LiableParty;
  userId: string | null;
  tripId: string | null;
  label: string;
  detail: string;
  /** Why they can't be invoiced, or null. */
  blockedReason: string | null;
}

const FABRIC_RUN = 'MaterialPickup';

export const TRIP_KIND_LABELS: Record<string, string> = {
  MaterialPickup: 'Fabric run (customer to tailor)',
  Delivery: 'Garment delivery (tailor to customer)',
  Return: 'Remake collection (customer to tailor)',
  FabricReturn: 'Fabric return (tailor to customer)',
};

export function isInvoiceable(orderStatus: string): boolean {
  return INVOICEABLE_ORDER_STATUSES.includes(orderStatus);
}

function standingInvoice(invoices: FabricInvoice[], userId: string | null): FabricInvoice | undefined {
  return invoices.find((invoice) => invoice.userId === userId && invoice.status !== 'Waived');
}

/**
 * The tailor and each trip's riders, in the order they held the fabric, with the same checks the API makes:
 * the tailor only once a rider handed the fabric over (or there was no fabric run), a rider only on a trip where they
 * confirmed collecting, and one standing invoice per person per order. Agreement acceptance is checked by the API.
 */
export function liableCandidates(custody: FabricCustody, formatTime: (value: string) => string): LiableCandidate[] {
  const fabricRuns = custody.trips.filter((trip) => trip.kind === FABRIC_RUN);
  const fabricNeverArrived = fabricRuns.length > 0 && fabricRuns.every((trip) => trip.droppedOffAtUtc === null);

  const tailor: LiableCandidate = {
    key: 'tailor',
    party: 'Tailor',
    userId: custody.tailorUserId,
    tripId: null,
    label: 'Tailor',
    detail: fabricNeverArrived
      ? 'The fabric never reached the tailor.'
      : fabricRuns.length === 0
        ? 'No fabric run: the tailor worked on fabric the customer brought.'
        : `Received the fabric ${formatTime(fabricRuns.find((trip) => trip.droppedOffAtUtc)!.droppedOffAtUtc!)}.`,
    blockedReason: fabricNeverArrived ? 'No rider handed the fabric over with the tailor’s PIN.' : null,
  };

  const riders = custody.trips.flatMap<LiableCandidate>((trip) => {
    const holders: Array<string | null> = trip.holderUserIds?.length ? trip.holderUserIds : [trip.riderUserId];
    const collected = trip.riderUserId !== null && trip.pickedUpAtUtc !== null;
    const handedOn = trip.droppedOffAtUtc ? `, handed on ${formatTime(trip.droppedOffAtUtc)}` : ', not handed on yet';
    const collectedText = `Collected ${formatTime(trip.pickedUpAtUtc ?? '')}${handedOn}. Trip ${trip.status}.`;
    return holders.map((holder, index) => ({
      key: `trip-${trip.tripId}-${index}`,
      party: 'Rider',
      userId: holder,
      tripId: trip.tripId,
      label:
        holders.length > 1
          ? `Rider ${index + 1} of ${holders.length} on ${TRIP_KIND_LABELS[trip.kind] ?? trip.kind}`
          : `Rider on ${TRIP_KIND_LABELS[trip.kind] ?? trip.kind}`,
      detail: !collected
        ? `Never confirmed collecting. Trip ${trip.status}.`
        : holders.length > 1
          ? `Riders passed the goods on during this trip; see the times on the order page. ${collectedText}`
          : collectedText,
      blockedReason: collected ? null : 'No rider confirmed collecting the goods on this trip.',
    }));
  });

  return [tailor, ...riders].map((candidate) => {
    const existing = candidate.blockedReason ? undefined : standingInvoice(custody.invoices, candidate.userId);
    if (!existing) return candidate;
    return { ...candidate, blockedReason: `Already invoiced (${existing.invoiceId}). Waive it first to issue another.` };
  });
}

/** True when an unpaid invoice is past its due date. */
export function isOverdue(invoice: FabricInvoice, now: Date = new Date()): boolean {
  return invoice.status === 'Unpaid' && new Date(invoice.dueAtUtc).getTime() < now.getTime();
}

export function invoiceChipClass(invoice: FabricInvoice): string {
  if (invoice.status === 'Paid') return 'tf-chip tf-chip-verified';
  if (invoice.status === 'Waived') return 'tf-chip tf-level-none';
  return isOverdue(invoice) ? 'tf-chip tf-chip-rejected' : 'tf-chip tf-chip-pending';
}

export function invoiceStatusLabel(invoice: FabricInvoice): string {
  return isOverdue(invoice) ? 'Overdue' : invoice.status;
}
