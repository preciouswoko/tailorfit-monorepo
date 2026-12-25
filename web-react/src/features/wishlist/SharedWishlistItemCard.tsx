import { useState } from 'react';
import type { SharedWishlistItem } from '../../shared/api/sharedWishlist';
import { PayForItemForm } from './PayForItemForm';
import { formatNaira } from './formatNaira';

interface SharedWishlistItemCardProps {
  shareToken: string;
  ownerFirstName: string;
  item: SharedWishlistItem;
}

export function SharedWishlistItemCard({ shareToken, ownerFirstName, item }: SharedWishlistItemCardProps) {
  const [paying, setPaying] = useState(false);
  const canPayOrder = item.status === 'ReadyToPay' && item.amountToPayMinor !== null;
  const canGiftNow =
    (item.status === 'NeedsDetails' || item.status === 'WaitingForTailor') &&
    item.giftAmountMinor != null &&
    item.giftAmountMinor > 0;
  const canPay = canPayOrder || canGiftNow;
  const payableMinor = canPayOrder ? item.amountToPayMinor! : (item.giftAmountMinor ?? null);

  return (
    <li className="tf-wishlist-item">
      {item.coverPhotoUrl ? (
        <img src={item.coverPhotoUrl} alt="" loading="lazy" />
      ) : (
        <div className="tf-wishlist-photo-empty" aria-hidden="true" />
      )}
      <div className="tf-wishlist-item-body">
        <h2>{item.title}</h2>
        {item.tailorBusinessName && <p className="tf-muted">By {item.tailorBusinessName}</p>}

        {canPayOrder ? (
          <p className="tf-wishlist-price">
            {formatNaira(item.amountToPayMinor!)} <span>in total, everything included</span>
          </p>
        ) : canGiftNow ? (
          <p className="tf-wishlist-price">
            {formatNaira(item.giftAmountMinor!)} <span>design price</span>
          </p>
        ) : (
          item.status !== 'Paid' && item.status !== 'Gifted' && item.priceMinor !== null && (
            <p className="tf-wishlist-price">{formatNaira(item.priceMinor)}</p>
          )
        )}

        {item.status === 'Paid' && <p className="tf-wishlist-paid">Already paid for</p>}
        {item.status === 'Gifted' && (
          <>
            <p className="tf-wishlist-paid">Already gifted</p>
            <p className="tf-muted">
              Waiting for {ownerFirstName} to finish their measurements and delivery details.
            </p>
          </>
        )}
        {canGiftNow && (
          <p className="tf-muted">
            Pay for the design now and we’ll notify {ownerFirstName} to add their size and delivery details. If unused
            after 30 days or cancelled, the money goes back to you.
          </p>
        )}
        {!canGiftNow && item.status === 'WaitingForTailor' && (
          <p className="tf-muted">The tailor hasn’t accepted this yet. Check back soon to pay for it.</p>
        )}
        {!canGiftNow && item.status === 'NeedsDetails' && (
          <p className="tf-muted">
            {ownerFirstName} still has to add their size and delivery details before this can be paid for.
          </p>
        )}

        {canPay && !paying && (
          <button className="tf-button" type="button" onClick={() => setPaying(true)}>
            {canGiftNow ? 'Gift this item' : 'Pay for this'}
          </button>
        )}
      </div>
      {canPay && paying && payableMinor !== null && (
        <PayForItemForm
          shareToken={shareToken}
          ownerFirstName={ownerFirstName}
          item={item}
          amountMinor={payableMinor}
          isGift={canGiftNow}
          onCancel={() => setPaying(false)}
        />
      )}
    </li>
  );
}
