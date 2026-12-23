import { useCallback, useEffect, useState } from 'react';
import { useParams, useSearchParams } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import { ApiError } from '../../shared/api/client';
import { fetchSharedWishlist, type SharedWishlist } from '../../shared/api/sharedWishlist';
import '../../styles/wishlist.css';
import { SharedWishlistItemCard } from './SharedWishlistItemCard';
import { useReturnedPayment, type ReturnedPaymentState } from './useReturnedPayment';

function PaymentNotice({ state, ownerFirstName }: { state: ReturnedPaymentState; ownerFirstName: string }) {
  if (state === 'none') return null;
  const text = {
    checking: 'Checking your payment…',
    succeeded: `Thank you! Your payment went through, and we’ve told ${ownerFirstName}.`,
    failed: 'That payment didn’t go through. You can try again below.',
    unconfirmed:
      'We couldn’t confirm your payment yet. If you were charged, Paystack will email you a receipt and this list will update. Please don’t pay again yet.',
  }[state];
  return (
    <div className="tf-notice" role="status">
      {text}
    </div>
  );
}

/** Tab title, and a request to search engines not to list a private link. */
function usePrivatePageHead(title: string) {
  useEffect(() => {
    const previousTitle = document.title;
    document.title = title;
    const robots = document.createElement('meta');
    robots.name = 'robots';
    robots.content = 'noindex, nofollow';
    document.head.append(robots);
    return () => {
      document.title = previousTitle;
      robots.remove();
    };
  }, [title]);
}

/** A customer's wishlist, opened from their link by someone who may not have the app or an account. */
export function SharedWishlistPage() {
  const { shareToken = '' } = useParams();
  const [search] = useSearchParams();
  const paymentState = useReturnedPayment(shareToken, search.get('reference'));
  const [wishlist, setWishlist] = useState<SharedWishlist | null>(null);
  const [error, setError] = useState<'notFound' | 'failed' | null>(null);

  usePrivatePageHead(wishlist ? `${wishlist.ownerFirstName}’s wishlist | TailorFit` : 'Wishlist | TailorFit');

  const load = useCallback(async () => {
    setError(null);
    try {
      setWishlist(await fetchSharedWishlist(shareToken));
    } catch (err) {
      setError(err instanceof ApiError && err.status === 404 ? 'notFound' : 'failed');
    }
  }, [shareToken]);

  // Loads on arrival, and again once a returned payment is known, so the item shows as paid.
  useEffect(() => {
    void load();
  }, [load, paymentState]);

  if (!wishlist && !error) {
    return (
      <div className="tf-auth-restoring">
        <RingTLoader size={64} variant="light" />
        <p>Opening the wishlist…</p>
      </div>
    );
  }

  return (
    <div className="tf-wishlist-page">
      <header className="tf-wishlist-header">
        <p>TailorFit</p>
        <h1>{wishlist ? `${wishlist.ownerFirstName}’s wishlist` : 'Wishlist'}</h1>
      </header>
      <main>
        {wishlist ? (
          <>
            <PaymentNotice state={paymentState} ownerFirstName={wishlist.ownerFirstName} />
            {wishlist.items.length === 0 ? (
              <p className="tf-muted">There’s nothing on this wishlist right now.</p>
            ) : (
              <>
                <p className="tf-muted">
                  Pay for something {wishlist.ownerFirstName} would love. You don’t need an account. If
                  the order is cancelled, the money goes back to you.
                </p>
                <ul className="tf-wishlist-items">
                  {wishlist.items.map((item) => (
                    <SharedWishlistItemCard
                      key={item.designId}
                      shareToken={shareToken}
                      ownerFirstName={wishlist.ownerFirstName}
                      item={item}
                    />
                  ))}
                </ul>
              </>
            )}
          </>
        ) : error === 'notFound' ? (
          <p className="tf-muted">This link doesn’t work any more. Ask the person who sent it for a new one.</p>
        ) : (
          <>
            <p className="tf-form-error" role="alert">
              The wishlist couldn’t be loaded. Check your connection and try again.
            </p>
            <button className="tf-button" type="button" onClick={() => void load()}>
              Try again
            </button>
          </>
        )}
      </main>
    </div>
  );
}
