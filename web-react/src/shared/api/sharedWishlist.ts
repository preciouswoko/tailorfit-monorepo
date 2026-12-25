import { apiRequest } from './client';

export type SharedWishlistItemStatus = 'NeedsDetails' | 'WaitingForTailor' | 'ReadyToPay' | 'Gifted' | 'Paid' | 'Unavailable';

export interface SharedWishlistItem {
  designId: string;
  title: string;
  tailorBusinessName: string | null;
  coverPhotoUrl: string | null;
  priceMinor: number | null;
  currency: string;
  status: SharedWishlistItemStatus;
  /** The order's full total. Set only when ReadyToPay. */
  amountToPayMinor: number | null;
  /** The design price a well-wisher can gift immediately before the customer finishes checkout. */
  giftAmountMinor?: number | null;
}

export interface SharedWishlist {
  ownerFirstName: string;
  items: SharedWishlistItem[];
}

export interface WishlistCheckout {
  reference: string;
  authorizationUrl: string;
  amountMinor: number;
  currency: string;
}

export interface WishlistPayment {
  reference: string;
  status: 'Pending' | 'Succeeded' | 'Failed';
  amountMinor: number;
  currency: string;
}

const basePath = (shareToken: string) => `/api/shared-wishlists/${encodeURIComponent(shareToken)}`;

export function fetchSharedWishlist(shareToken: string): Promise<SharedWishlist> {
  return apiRequest<SharedWishlist>(basePath(shareToken));
}

export function payForWishlistItem(
  shareToken: string,
  designId: string,
  payer: { payerName: string; payerEmail: string }
): Promise<WishlistCheckout> {
  return apiRequest<WishlistCheckout>(`${basePath(shareToken)}/items/${encodeURIComponent(designId)}/payments`, {
    method: 'POST',
    body: JSON.stringify(payer),
  });
}

export function fetchWishlistPayment(shareToken: string, reference: string): Promise<WishlistPayment> {
  return apiRequest<WishlistPayment>(`${basePath(shareToken)}/payments/${encodeURIComponent(reference)}`);
}
