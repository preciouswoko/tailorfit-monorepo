/**
 * Fired after a KYC decision so any mounted screen that shows a pending count (such as Overview) can reload.
 * The queue itself refetches directly; this only keeps other views in step.
 */
export const KYC_CHANGED_EVENT = 'tailorfit:kyc-changed';

export function notifyKycChanged(): void {
  window.dispatchEvent(new Event(KYC_CHANGED_EVENT));
}
