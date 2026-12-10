import { STATUS_LABELS, type AdminOrderParty, type OrderStatus } from '../../shared/api/orders';

export function statusLabel(status: string): string {
  return STATUS_LABELS[status as OrderStatus] ?? status;
}

/** Chip colour for an order stage: settled green, problems red, waiting gold, everything else pending. */
export function orderChipClass(status: string): string {
  switch (status) {
    case 'Completed':
      return 'tf-chip tf-chip-verified';
    case 'Cancelled':
    case 'Disputed':
      return 'tf-chip tf-chip-rejected';
    case 'Rework':
    case 'Delivered':
      return 'tf-chip tf-chip-warning';
    default:
      return 'tf-chip tf-chip-pending';
  }
}

export function partyName(party: AdminOrderParty | null | undefined): string {
  if (!party) return '—';
  return party.fullName ?? party.userId;
}
