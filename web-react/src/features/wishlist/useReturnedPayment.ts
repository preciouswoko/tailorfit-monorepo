import { useEffect, useState } from 'react';
import { fetchWishlistPayment } from '../../shared/api/sharedWishlist';

const POLL_MS = 3000;
const MAX_CHECKS = 20;

export type ReturnedPaymentState = 'none' | 'checking' | 'succeeded' | 'failed' | 'unconfirmed';

/** After checkout the payment provider sends the payer back with a reference. Checks it until the result is known. */
export function useReturnedPayment(shareToken: string, reference: string | null): ReturnedPaymentState {
  const [state, setState] = useState<ReturnedPaymentState>(reference ? 'checking' : 'none');

  useEffect(() => {
    if (!reference) {
      setState('none');
      return;
    }

    let cancelled = false;
    let timer: number | undefined;
    setState('checking');

    const check = async (attempt: number) => {
      let status: string | null = null;
      try {
        status = (await fetchWishlistPayment(shareToken, reference)).status;
      } catch {
        // A dropped connection or a slow provider: keep checking, the payment may still have worked.
      }
      if (cancelled) return;
      if (status === 'Succeeded') setState('succeeded');
      else if (status === 'Failed') setState('failed');
      else if (attempt >= MAX_CHECKS) setState('unconfirmed');
      else timer = window.setTimeout(() => void check(attempt + 1), POLL_MS);
    };

    void check(1);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [shareToken, reference]);

  return state;
}
