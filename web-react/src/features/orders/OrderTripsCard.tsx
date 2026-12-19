import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import { fetchOrderTrips, reassignTrip, TRIP_REASON_MAX, type AdminTrip } from '../../shared/api/orders';
import { errorText, formatDate, formatMinor } from '../payouts/format';
import { ReasonAction } from '../payouts/shared';

const KIND_LABELS: Record<string, string> = {
  MaterialPickup: 'Fabric run (customer to tailor)',
  Delivery: 'Garment run (tailor to customer)',
  Return: 'Remake collection (customer to tailor)',
  FabricReturn: 'Fabric return (tailor to customer)',
};

const STAGE_LABELS: Record<string, string> = {
  pickup: 'Picked up',
  dropoff: 'Dropped off',
};

/** The order's rider trips with their handovers. An admin can move an unfinished trip to another rider. */
export function OrderTripsCard({ orderId, onChanged }: { orderId: string; onChanged: () => void }) {
  const [trips, setTrips] = useState<AdminTrip[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setTrips((await fetchOrderTrips(orderId)).items);
    } catch (err) {
      setError(errorText(err, 'Could not load the trips.'));
    }
  }, [orderId]);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <div className="tf-card">
      <h3 className="tf-panel-heading">Rider trips and handovers</h3>
      {error ? (
        <div className="tf-inline-state" role="alert">
          <p>{error}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : !trips ? (
        <div className="tf-inline-state">
          <RingTLoader size={32} />
        </div>
      ) : trips.length === 0 ? (
        <p className="tf-empty">No trips yet. The fabric run is planned when the order is paid, the garment run when it is ready.</p>
      ) : (
        <div className="tf-overview-grid">
          {trips.map((trip) => (
            <TripBlock key={`${trip.tripId}-${trip.status}-${trip.riderUserId}`} trip={trip} onReassigned={() => { void load(); onChanged(); }} />
          ))}
        </div>
      )}
    </div>
  );
}

function TripBlock({ trip, onReassigned }: { trip: AdminTrip; onReassigned: () => void }) {
  const [riderId, setRiderId] = useState('');
  const [notice, setNotice] = useState<string | null>(null);
  const open = trip.status !== 'Completed' && trip.status !== 'Cancelled';

  return (
    <div className="tf-form-stack">
      <div className="tf-inline-row">
        <strong>{KIND_LABELS[trip.kind] ?? trip.kind}</strong>
        <span className={trip.status === 'Completed' ? 'tf-chip tf-chip-verified' : trip.status === 'Cancelled' ? 'tf-chip tf-chip-rejected' : 'tf-chip tf-chip-pending'}>
          {trip.status}
        </span>
      </div>
      <dl className="tf-detail-list">
        <dt>Trip</dt>
        <dd className="tf-mono">{trip.tripId}</dd>
        <dt>Route</dt>
        <dd>
          {trip.fromArea} to {trip.toArea} · {(trip.distanceMeters / 1000).toFixed(1)} km
        </dd>
        <dt>Rider</dt>
        <dd className="tf-mono">{trip.riderId ?? 'Searching for a rider'}</dd>
        <dt>Customer fee</dt>
        <dd>{formatMinor(trip.feeMinor, trip.currency)}</dd>
        <dt>Rider pay</dt>
        <dd>{formatMinor(trip.riderPayMinor, trip.currency)}</dd>
        <dt>Assigned</dt>
        <dd>{formatDate(trip.assignedAtUtc)}</dd>
        {(trip.handovers ?? []).map((handover) => (
          <HandoverRow key={handover.stage} stage={handover.stage} at={handover.recordedAtUtc} photoUrl={handover.photoUrl} />
        ))}
        {trip.handoverLockedUntilUtc && new Date(trip.handoverLockedUntilUtc) > new Date() && (
          <>
            <dt>Paused</dt>
            <dd>Too many wrong codes. Handovers resume at {formatDate(trip.handoverLockedUntilUtc)}.</dd>
          </>
        )}
      </dl>
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      {open && (
        <>
          <label className="tf-field">
            <span>Move to rider (rider id, or leave empty to find the next rider)</span>
            <input className="tf-input tf-mono" value={riderId} onChange={(event) => setRiderId(event.target.value)} />
          </label>
          <ReasonAction
            label="Reassign trip"
            maxLength={TRIP_REASON_MAX}
            placeholder="Why this trip is moving, for example the rider's bike broke down."
            confirmText={
              riderId.trim()
                ? `Give this trip to rider ${riderId.trim()}? The current rider is taken off it.`
                : 'Take this trip off the current rider and offer it to the next nearest rider?'
            }
            onConfirm={async (reason) => {
              await reassignTrip(trip.tripId, riderId.trim() || null, reason);
              setNotice('Trip reassigned.');
              onReassigned();
            }}
          />
        </>
      )}
    </div>
  );
}

function HandoverRow({ stage, at, photoUrl }: { stage: string; at: string; photoUrl: string | null }) {
  return (
    <>
      <dt>{STAGE_LABELS[stage.toLowerCase()] ?? stage}</dt>
      <dd>
        {formatDate(at)}
        {photoUrl && (
          <>
            {' · '}
            <a className="tf-table-link" href={photoUrl} target="_blank" rel="noreferrer noopener">
              Photo
            </a>
          </>
        )}
      </dd>
    </>
  );
}
