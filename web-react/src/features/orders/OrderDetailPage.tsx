import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { RingTLoader } from '../../components/RingTLoader';
import {
  fetchAdminOrder,
  fetchOrderTimeline,
  type AdminOrderDetail,
  type OrderAddress,
  type OrderTimeline,
} from '../../shared/api/orders';
import { fetchTickets, type AdminTicket } from '../../shared/api/support';
import { useAuth } from '../auth/AuthContext';
import { errorText, formatDate, formatMinor } from '../payouts/format';
import { FabricReturnCard } from './FabricReturnCard';
import { OrderActions } from './OrderActions';
import { OrderMoneyCard } from './OrderMoneyCard';
import { OrderPhotosCard } from './OrderPhotosCard';
import { OrderTripsCard } from './OrderTripsCard';
import { ScanFaultCard } from './ScanFaultCard';
import { orderChipClass, statusLabel } from './orderFormat';

/** One order for operations: who is on it, its timeline, trips, money and support tickets, and the admin moves. */
export function OrderDetailPage() {
  const { orderId = '' } = useParams();
  const { hasPermission } = useAuth();
  const [detail, setDetail] = useState<AdminOrderDetail | null>(null);
  const [timeline, setTimeline] = useState<OrderTimeline | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [loadedOrder, loadedTimeline] = await Promise.all([fetchAdminOrder(orderId), fetchOrderTimeline(orderId)]);
      setDetail(loadedOrder);
      setTimeline(loadedTimeline);
    } catch (err) {
      setError(errorText(err, 'Could not load this order.'));
    } finally {
      setLoading(false);
    }
  }, [orderId]);

  useEffect(() => {
    void load();
  }, [load]);

  const changed = () => {
    setVersion((v) => v + 1);
    void load();
  };

  if (loading && !detail) {
    return (
      <div className="tf-card tf-inline-state" aria-live="polite">
        <RingTLoader size={48} />
        <p>Loading order…</p>
      </div>
    );
  }

  if (error || !detail) {
    return (
      <div className="tf-card tf-inline-state" role="alert">
        <p>{error ?? 'This order could not be found.'}</p>
        <div className="tf-inline-row">
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
          <Link className="tf-table-link" to="/orders">
            Back to orders
          </Link>
        </div>
      </div>
    );
  }

  const { order } = detail;
  const exceptions = timeline?.exceptions ?? null;
  const photos = timeline?.photos ?? [];
  const unusual = order.measurements?.unusual ?? [];

  return (
    <section className="tf-stack">
      <div className="tf-card">
        <div className="tf-section-head">
          <Link className="tf-table-link" to="/orders">
            ← All orders
          </Link>
          <span className="tf-mono">{order.orderId}</span>
        </div>
        <div className="tf-detail-title">
          <h3>{order.title}</h3>
          <span className={orderChipClass(order.status)}>{statusLabel(order.status)}</span>
          {detail.statusBeforeDispute && (
            <span className="tf-muted">stopped at {statusLabel(detail.statusBeforeDispute)}</span>
          )}
        </div>
        <div className="tf-mini-grid">
          <Mini label="Customer pays" value={formatMinor(order.charges?.totalMinor ?? order.priceMinor, order.currency)} />
          <Mini label="Garment price" value={formatMinor(order.priceMinor, order.currency)} />
          {order.charges?.voucherCode && (
            <Mini
              label={`Voucher ${order.charges.voucherCode}`}
              value={formatMinor(order.charges.lines.find((line) => line.kind === 'Discount')?.amountMinor, order.currency)}
            />
          )}
          <Mini label="Delivery" value={order.deliveryMethod === 'SelfPickup' ? 'Customer collects' : 'TailorFit rider'} />
          <Mini label="Fabric to collect" value={order.requiresMaterialPickup ? 'Yes' : 'No'} />
          <Mini
            label="Ready by"
            value={
              order.completionDate &&
              exceptions?.originalCompletionDate &&
              exceptions.originalCompletionDate !== order.completionDate
                ? `${order.completionDate} (originally ${exceptions.originalCompletionDate})`
                : (order.completionDate ?? '—')
            }
          />
          <Mini label="Placed" value={formatDate(order.placedAtUtc)} />
        </div>
      </div>

      {exceptions && (
        <div className="tf-card">
          <div className="tf-section-head">
            <h3 className="tf-panel-heading">Deadlines, remakes and exceptions</h3>
            {exceptions.cancelledForLateTailor && (
              <span className="tf-chip tf-chip-rejected">Cancelled for late tailor</span>
            )}
            {exceptions.lateSinceUtc && !exceptions.cancelledForLateTailor && (
              <span className="tf-chip tf-chip-warning">Late</span>
            )}
          </div>
          <dl className="tf-detail-list">
            <dt>Current completion date</dt>
            <dd>{order.completionDate ?? '—'}</dd>
            <dt>Original completion date</dt>
            <dd>{exceptions.originalCompletionDate ?? '—'}</dd>
            <dt>Late since</dt>
            <dd>{exceptions.lateSinceUtc ? formatDate(exceptions.lateSinceUtc) : 'On time'}</dd>
            <dt>Remakes used</dt>
            <dd>
              {exceptions.remakesUsed} of 2 ({exceptions.remakesLeft} left)
              {exceptions.remakeAllowedUntilUtc && (
                <span className="tf-muted">
                  {' · '}window until {formatDate(exceptions.remakeAllowedUntilUtc)}
                </span>
              )}
            </dd>
            {exceptions.remakeDueDate && (
              <>
                <dt>Remake due</dt>
                <dd>{exceptions.remakeDueDate}</dd>
              </>
            )}
            <dt>Finished late</dt>
            <dd>
              {exceptions.finishedLate
                ? "Yes. If the customer says it isn't finished, check the tailor's photo, then cancel with a full refund or send it back to Sewing."
                : 'No'}
            </dd>
            <dt>Unusual measurements</dt>
            <dd>
              {unusual.length === 0
                ? 'None'
                : unusual.map((m) => `${m.field.replace(/Cm$/, '')} ${m.valueCm} cm (usually ${m.usualMinCm} to ${m.usualMaxCm})`).join(', ')}
            </dd>
            <dt>Cancelled for late tailor</dt>
            <dd>{exceptions.cancelledForLateTailor ? 'Yes (full refund to customer; tailor charged)' : 'No'}</dd>
            <dt>Extension request</dt>
            <dd>
              {exceptions.extension ? (
                <div className="tf-stack">
                  <div className="tf-inline-row">
                    <span>
                      {exceptions.extension.previousDate} → {exceptions.extension.requestedDate}
                    </span>
                    <span
                      className={
                        exceptions.extension.status === 'Accepted'
                          ? 'tf-chip tf-chip-verified'
                          : exceptions.extension.status === 'Rejected'
                            ? 'tf-chip tf-chip-rejected'
                            : 'tf-chip tf-chip-warning'
                      }
                    >
                      {exceptions.extension.status}
                    </span>
                  </div>
                  {exceptions.extension.reason && <div>{exceptions.extension.reason}</div>}
                  <div className="tf-muted">
                    Requested {formatDate(exceptions.extension.requestedAtUtc)}
                    {exceptions.extension.answeredAtUtc
                      ? ` · Answered ${formatDate(exceptions.extension.answeredAtUtc)}`
                      : ''}
                  </div>
                </div>
              ) : (
                'None'
              )}
            </dd>
          </dl>
        </div>
      )}

      {exceptions?.fabricReturn && (
        <FabricReturnCard orderId={order.orderId} fabricReturn={exceptions.fabricReturn} onChanged={changed} />
      )}
      {exceptions && exceptions.remakesUsed > 0 && order.measurements?.isEstimate && order.deliveryMethod === 'Delivery' && hasPermission('finance') && (
        <ScanFaultCard
          orderId={order.orderId}
          currency={order.currency}
          scanned={order.measurements.values ?? {}}
          scanFaultAtUtc={order.scanFaultAtUtc ?? null}
          onChanged={changed}
        />
      )}
      {photos.length > 0 && <OrderPhotosCard photos={photos} />}

      <div className="tf-overview-grid">
        <div className="tf-card">
          <h3 className="tf-panel-heading">People on this order</h3>
          <dl className="tf-detail-list">
            <Contact label="Customer" contact={detail.customer} />
            <Contact label="Tailor" contact={detail.tailor} linkToUser={hasPermission('users_kyc')} />
            {detail.riders.length === 0 ? (
              <>
                <dt>Rider</dt>
                <dd>{order.deliveryMethod === 'SelfPickup' ? 'None (self pickup)' : 'Not assigned yet'}</dd>
              </>
            ) : (
              detail.riders.map((rider) => <Contact key={rider.userId} label="Rider" contact={rider} />)
            )}
          </dl>
          <h3 className="tf-panel-heading">Addresses</h3>
          <dl className="tf-detail-list">
            <dt>Delivery</dt>
            <dd>{addressText(order.deliveryAddress)}</dd>
            {order.requiresMaterialPickup && (
              <>
                <dt>Fabric pickup</dt>
                <dd>{addressText(order.materialPickupAddress)}</dd>
              </>
            )}
            {order.notes && (
              <>
                <dt>Note to tailor</dt>
                <dd>{order.notes}</dd>
              </>
            )}
          </dl>
        </div>

        <OrderActions detail={detail} onMoved={changed} />
      </div>

      <div className="tf-overview-grid">
        <div className="tf-card">
          <h3 className="tf-panel-heading">Timeline</h3>
          <ol className="tf-plain-list">
            {[...order.events].reverse().map((event) => (
              <li key={event.sequence} className="tf-event-row">
                <div className="tf-inline-row">
                  <span className={orderChipClass(event.toStatus)}>{statusLabel(event.toStatus)}</span>
                  <span className="tf-muted">
                    by {event.actorName ? `${event.actor} ${event.actorName}` : event.actor} · {formatDate(event.occurredAtUtc)}
                  </span>
                </div>
                {event.reason && <div>{event.reason}</div>}
              </li>
            ))}
          </ol>
        </div>

        {hasPermission('support') && <OrderTicketsCard orderId={order.orderId} />}
      </div>

      {order.deliveryMethod === 'Delivery' && <OrderTripsCard key={`trips-${version}`} orderId={order.orderId} onChanged={changed} />}
      {hasPermission('finance') && (
        <OrderMoneyCard key={`money-${version}`} orderId={order.orderId} orderStatus={order.status} />
      )}
    </section>
  );
}

function Mini({ label, value }: { label: string; value: string }) {
  return (
    <div className="tf-mini">
      <span>{label}</span>
      <strong>{value}</strong>
    </div>
  );
}

function Contact({
  label,
  contact,
  linkToUser = false,
}: {
  label: string;
  contact: AdminOrderDetail['customer'];
  linkToUser?: boolean;
}) {
  return (
    <>
      <dt>{label}</dt>
      <dd>
        <div>{contact.fullName ?? 'Unknown user'}</div>
        <div className="tf-muted">{[contact.email, contact.phoneNumber].filter(Boolean).join(' · ') || '—'}</div>
        <div className="tf-muted tf-mono">
          {linkToUser ? (
            <Link className="tf-table-link" to={`/users?user=${encodeURIComponent(contact.userId)}`}>
              {contact.userId}
            </Link>
          ) : (
            contact.userId
          )}
        </div>
      </dd>
    </>
  );
}

function addressText(address: OrderAddress | null): string {
  if (!address) return '—';
  const parts = [address.line, address.city, address.region, address.countryCode].filter(Boolean).join(', ');
  return [parts, address.phoneNumber, address.directions].filter(Boolean).join(' · ') || '—';
}

/** Support tickets raised about this order by any of its people. */
function OrderTicketsCard({ orderId }: { orderId: string }) {
  const [tickets, setTickets] = useState<AdminTicket[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let live = true;
    fetchTickets({ orderId, pageSize: 20 })
      .then((page) => live && setTickets(page.items))
      .catch((err) => live && setError(errorText(err, 'Could not load tickets.')));
    return () => {
      live = false;
    };
  }, [orderId]);

  return (
    <div className="tf-card">
      <h3 className="tf-panel-heading">Support tickets</h3>
      {error ? (
        <p className="tf-form-error">{error}</p>
      ) : !tickets ? (
        <div className="tf-inline-state">
          <RingTLoader size={32} />
        </div>
      ) : tickets.length === 0 ? (
        <p className="tf-empty">Nobody has raised a ticket about this order.</p>
      ) : (
        <ul className="tf-plain-list">
          {tickets.map((ticket) => (
            <li key={ticket.id} className="tf-event-row">
              <div className="tf-inline-row">
                <Link className="tf-table-link" to={`/support?ticket=${encodeURIComponent(ticket.id)}`}>
                  {ticket.subject}
                </Link>
                <span className={ticket.status === 'Open' ? 'tf-chip tf-chip-warning' : 'tf-chip tf-chip-verified'}>
                  {ticket.status}
                </span>
              </div>
              <div className="tf-muted">
                {ticket.requester.role} {ticket.requester.fullName ?? ticket.requester.userId} · {formatDate(ticket.createdAtUtc)}
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
