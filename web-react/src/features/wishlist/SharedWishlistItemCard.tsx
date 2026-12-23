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
  const canPay = item.status === 'ReadyToPay' && item.amountToPayMinor !== null;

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

        {canPay ? (
          <p className="tf-wishlist-price">
            {formatNaira(item.amountToPayMinor!)} <span>in total, everything included</span>
          </p>
        ) : (
          item.status !== 'Paid' && item.priceMinor !== null && <p className="tf-wishlist-price">{formatNaira(item.priceMinor)}</p>
        )}

        {item.status === 'Paid' && <p className="tf-wishlist-paid">Already paid for</p>}
        {item.status === 'WaitingForTailor' && (
          <p className="tf-muted">The tailor hasn’t accepted this yet. Check back soon to pay for it.</p>
        )}
        {item.status === 'NeedsDetails' && (
          <p className="tf-muted">{ownerFirstName} still has to add their size and delivery details before this can be paid for.</p>
        )}

        {canPay && !paying && (
          <button className="tf-button" type="button" onClick={() => setPaying(true)}>
            Pay for this
          </button>
        )}
      </div>
      {canPay && paying && (
        <PayForItemForm
          shareToken={shareToken}
          ownerFirstName={ownerFirstName}
          item={item}
          onCancel={() => setPaying(false)}
        />
      )}
    </li>
  );
}
