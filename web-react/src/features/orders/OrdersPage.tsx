import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import { fetchAdminOrders, ORDER_STATUSES, type AdminOrderSummary } from '../../shared/api/orders';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { errorText, formatDate, formatMinor } from '../payouts/format';
import { Pager, useDebouncedValue } from '../payouts/shared';
import { orderChipClass, partyName, statusLabel } from './orderFormat';

const PAGE_SIZE = 20;

const ORDER_COLUMNS: CsvColumn<AdminOrderSummary>[] = [
  { header: 'Order ID', value: (o) => o.orderId },
  { header: 'Title', value: (o) => o.title },
  { header: 'Stage', value: (o) => statusLabel(o.status) },
  { header: 'Stopped Before Dispute', value: (o) => (o.statusBeforeDispute ? statusLabel(o.statusBeforeDispute) : '') },
  { header: 'Customer', value: (o) => partyName(o.customer) },
  { header: 'Customer ID', value: (o) => o.customer.userId },
  { header: 'Tailor', value: (o) => partyName(o.tailor) },
  { header: 'Tailor ID', value: (o) => o.tailor.userId },
  { header: 'Delivery Method', value: (o) => o.deliveryMethod },
  {
    header: 'Riders',
    value: (o) =>
      o.deliveryMethod === 'SelfPickup'
        ? 'Self pickup'
        : o.riders.map(partyName).join('; '),
  },
  { header: 'Amount', value: (o) => formatMinor(o.totalMinor || o.priceMinor, o.currency) },
  { header: 'Currency', value: (o) => o.currency },
  { header: 'Last Updated (UTC)', value: (o) => o.updatedAtUtc },
];

/** The quick views at the top of the select, then every single stage. */
const VIEWS: Array<{ id: string; label: string; group?: string; status?: string }> = [
  { id: 'all', label: 'All orders' },
  { id: 'InProgress', label: 'In progress', group: 'InProgress' },
  { id: 'Disputed', label: 'Disputed', status: 'Disputed' },
  { id: 'Completed', label: 'Completed', group: 'Completed' },
  { id: 'Cancelled', label: 'Cancelled', group: 'Cancelled' },
  ...ORDER_STATUSES.filter((s) => !['Disputed', 'Completed', 'Cancelled'].includes(s)).map((s) => ({
    id: `stage:${s}`,
    label: `Stage: ${statusLabel(s)}`,
    status: s,
  })),
];

/** Every marketplace order with its stage, tailor and riders. Search by order id or anyone's name, email or phone. */
export function OrdersPage() {
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const viewId = VIEWS.some((v) => v.id === params.get('view')) ? params.get('view')! : 'all';
  const view = VIEWS.find((v) => v.id === viewId)!;
  const [search, setSearch] = useState(params.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminOrderSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAdminOrders({
        status: view.status,
        group: view.group,
        search: debouncedSearch || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load orders.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [view.status, view.group, debouncedSearch, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch]);

  useEffect(() => {
    void load();
  }, [load]);

  const changeView = (next: string) => {
    const updated = new URLSearchParams(params);
    updated.set('view', next);
    setParams(updated, { replace: true });
    setPage(1);
  };

  const open = (orderId: string) => navigate(`/orders/${encodeURIComponent(orderId)}`);

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchAdminOrders({
          status: view.status,
          group: view.group,
          search: debouncedSearch || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [view.status, view.group, debouncedSearch]
  );

  return (
    <section className="tf-stack">
      <div className="tf-card tf-split">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Show</span>
            <select className="tf-select" value={viewId} onChange={(event) => changeView(event.target.value)}>
              {VIEWS.map((option) => (
                <option key={option.id} value={option.id}>
                  {option.label}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>Search</span>
            <input
              className="tf-input"
              value={search}
              maxLength={100}
              onChange={(event) => {
                setSearch(event.target.value);
              }}
              placeholder="Order id, or a customer's, tailor's or rider's name, email or phone"
            />
          </label>
          <ExportButtons
            filename="tailorfit-orders"
            columns={ORDER_COLUMNS}
            loadRows={loadAllForExport}
            disabled={loading}
            count={result?.total ?? 0}
          />
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} orders</span>
        </div>

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading orders…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No orders match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Order</th>
                  <th>Stage</th>
                  <th>Customer</th>
                  <th>Tailor</th>
                  <th>Rider</th>
                  <th>Customer pays</th>
                  <th>Last change</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((order) => (
                  <tr
                    key={order.orderId}
                    tabIndex={0}
                    onClick={() => open(order.orderId)}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        open(order.orderId);
                      }
                    }}
                  >
                    <td>
                      <Link
                        className="tf-table-link tf-mono"
                        to={`/orders/${encodeURIComponent(order.orderId)}`}
                        onClick={(event) => event.stopPropagation()}
                      >
                        {order.orderId}
                      </Link>
                      <div className="tf-muted">{order.title}</div>
                    </td>
                    <td>
                      <span className={orderChipClass(order.status)}>{statusLabel(order.status)}</span>
                      {order.statusBeforeDispute && (
                        <div className="tf-muted">stopped at {statusLabel(order.statusBeforeDispute)}</div>
                      )}
                    </td>
                    <td>{partyName(order.customer)}</td>
                    <td>{partyName(order.tailor)}</td>
                    <td>
                      {order.deliveryMethod === 'SelfPickup'
                        ? 'Self pickup'
                        : order.riders.length === 0
                          ? '—'
                          : order.riders.map(partyName).join(', ')}
                    </td>
                    <td>{formatMinor(order.totalMinor || order.priceMinor, order.currency)}</td>
                    <td>{formatDate(order.updatedAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>
    </section>
  );
}
