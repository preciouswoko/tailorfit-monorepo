import { useState, type FormEvent } from 'react';
import { payForWishlistItem, type SharedWishlistItem } from '../../shared/api/sharedWishlist';
import { formatNaira } from './formatNaira';

interface PayForItemFormProps {
  shareToken: string;
  ownerFirstName: string;
  item: SharedWishlistItem;
  amountMinor: number;
  isGift?: boolean;
  onCancel: () => void;
}

/** Name and email, then on to the payment provider's own checkout page. */
export function PayForItemForm({
  shareToken,
  ownerFirstName,
  item,
  amountMinor,
  isGift = false,
  onCancel,
}: PayForItemFormProps) {
  const [payerName, setPayerName] = useState('');
  const [payerEmail, setPayerEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const checkout = await payForWishlistItem(shareToken, item.designId, {
        payerName: payerName.trim(),
        payerEmail: payerEmail.trim(),
      });
      window.location.assign(checkout.authorizationUrl);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'The payment could not be started. Try again.');
      setBusy(false);
    }
  };

  return (
    <form className="tf-wishlist-form" onSubmit={handleSubmit}>
      <label className="tf-field">
        <span>Your name</span>
        <input
          className="tf-input"
          value={payerName}
          onChange={(event) => setPayerName(event.target.value)}
          autoComplete="name"
          maxLength={80}
          autoFocus
          required
        />
      </label>
      <label className="tf-field">
        <span>Your email</span>
        <input
          className="tf-input"
          type="email"
          value={payerEmail}
          onChange={(event) => setPayerEmail(event.target.value)}
          autoComplete="email"
          maxLength={254}
          required
        />
      </label>
      <p className="tf-muted">
        {ownerFirstName} will see your name. Your email is only for the receipt from Paystack, who take the payment.
      </p>
      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
      <button className="tf-button" type="submit" disabled={busy}>
        {busy
          ? 'Opening Paystack…'
          : isGift
            ? `Continue to gift ${formatNaira(amountMinor)}`
            : `Continue to pay ${formatNaira(amountMinor)}`}
      </button>
      <button className="tf-button tf-button-secondary" type="button" onClick={onCancel} disabled={busy}>
        Cancel
      </button>
    </form>
  );
}
