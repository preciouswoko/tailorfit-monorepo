import type { OrderPhoto } from '../../shared/api/orders';
import { formatDate } from '../payouts/format';

const KIND_LABELS: Record<string, string> = {
  Ready: 'Finished garment',
  FabricReturn: 'Fabric going back to the customer',
};

/** The tailor's proof photos, newest first. */
export function OrderPhotosCard({ photos }: { photos: OrderPhoto[] }) {
  return (
    <div className="tf-card">
      <h3 className="tf-panel-heading">The tailor's photos</h3>
      <div className="tf-photo-grid">
        {[...photos].reverse().map((photo) => {
          const label = KIND_LABELS[photo.kind] ?? photo.kind;
          return (
            <figure key={`${photo.kind}-${photo.takenAtUtc}`}>
              {photo.url ? (
                <a href={photo.url} target="_blank" rel="noreferrer noopener">
                  <img src={photo.url} alt={label} loading="lazy" />
                </a>
              ) : (
                <div className="tf-photo-missing">Deleted</div>
              )}
              <figcaption>
                {label}
                <br />
                <span className="tf-muted">{formatDate(photo.takenAtUtc)}</span>
              </figcaption>
            </figure>
          );
        })}
      </div>
    </div>
  );
}
