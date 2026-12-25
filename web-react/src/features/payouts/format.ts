const naira = new Intl.NumberFormat('en-NG', { style: 'currency', currency: 'NGN', maximumFractionDigits: 2 });

/** Kobo to a naira string, for example 2450000_00 to ₦2,450,000.00. */
export function formatMinor(minor: number | null | undefined, currency = 'NGN'): string {
  if (minor === null || minor === undefined) return '—';
  if (currency !== 'NGN') return `${(minor / 100).toFixed(2)} ${currency}`;
  return naira.format(minor / 100);
}

/** Basis points to a percentage string, for example 2000 to 20%. */
export function formatBps(bps: number | null | undefined): string {
  if (bps === null || bps === undefined) return '—';
  return `${(bps / 100).toLocaleString(undefined, { maximumFractionDigits: 2 })}%`;
}

/** A naira amount typed by an admin to kobo, or null when empty or not a positive number. */
export function parseNaira(text: string): number | null {
  const cleaned = text.replace(/[₦,\s]/g, '');
  if (!/^\d+(\.\d{1,2})?$/.test(cleaned)) return null;
  return Math.round(Number(cleaned) * 100);
}

/** A percentage typed by an admin to basis points, or null when empty or not a number in range. */
export function parsePercent(text: string, maxPercent = 100): number | null {
  const cleaned = text.replace(/[%\s]/g, '');
  if (!/^\d+(\.\d{1,2})?$/.test(cleaned)) return null;
  const value = Number(cleaned);
  if (value > maxPercent) return null;
  return Math.round(value * 100);
}

export function formatDate(value: string | null | undefined): string {
  return value ? new Date(value).toLocaleString() : '—';
}

export function errorText(error: unknown, fallback: string): string {
  return error instanceof Error ? error.message : fallback;
}

export const PURPOSE_LABELS: Record<string, string> = {
  TailorAdvance: 'Tailor advance',
  TailorBalance: 'Tailor balance',
  TripChargeReturn: 'Remake trip given back',
  TripPay: 'Rider trip',
};

export const REFUND_KIND_LABELS: Record<string, string> = {
  Cancellation: 'Cancellation',
  Admin: 'Admin refund',
  ExtrasBuffer: 'Unused extras',
};

export function statusChipClass(status: string): string {
  switch (status) {
    case 'Paid':
    case 'Processed':
    case 'Succeeded':
      return 'tf-chip tf-chip-verified';
    case 'Failed':
      return 'tf-chip tf-chip-rejected';
    case 'Held':
      return 'tf-chip tf-chip-warning';
    default:
      return 'tf-chip tf-chip-pending';
  }
}

const wholeNaira = new Intl.NumberFormat('en-NG', { style: 'currency', currency: 'NGN', maximumFractionDigits: 0 });

/** Kobo to whole naira for the KPI cards, for example 2450000_00 to ₦2,450,000. */
export function formatWholeNaira(minor: number): string {
  return wholeNaira.format(Math.round(minor / 100));
}
