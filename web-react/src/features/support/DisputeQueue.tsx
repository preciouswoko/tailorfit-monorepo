import { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import { fetchAdminOrders, type AdminOrderSummary } from '../../shared/api/orders';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { partyName, statusLabel } from '../orders/orderFormat';
import { errorText, formatDate, formatMinor } from '../payouts/format';
import { Pager } from '../payouts/shared';

const PAGE_SIZE = 20;

const DISPUTE_COLUMNS: CsvColumn<AdminOrderSummary>[] = [
  { header: 'Order ID', value: (o) => o.orderId },
  { header: 'Title', value: (o) => o.title },
  { header: 'Stopped At', value: (o) => (o.statusBeforeDispute ? statusLabel(o.statusBeforeDispute) : '') },
  { header: 'Customer', value: (o) => partyName(o.customer) },
  { header: 'Customer ID', value: (o) => o.customer.userId },
  { header: 'Tailor', value: (o) => partyName(o.tailor) },
  { header: 'Tailor ID', value: (o) => o.tailor.userId },
  { header: 'Amount', value: (o) => formatMinor(o.totalMinor || o.priceMinor, o.currency) },
  { header: 'Currency', value: (o) => o.currency },
  { header: 'Disputed (UTC)', value: (o) => o.updatedAtUtc },
];

/** Orders paused by a dispute. Each opens the order page, where an admin settles it. */
export function DisputeQueue() {
  const navigate = useNavigate();
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminOrderSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setResult(await fetchAdminOrders({ status: 'Disputed', page, pageSize: PAGE_SIZE }));
    } catch (err) {
      setError(errorText(err, 'Could not load disputed orders.'));
    } finally {
      setLoading(false);
    }
  }, [page]);

  useEffect(() => {
    void load();
  }, [load]);

  const open = (orderId: string) => navigate(`/orders/${encodeURIComponent(orderId)}`);

  const loadAllForExport = useCallback(
    () => fetchAllPages((p, ps) => fetchAdminOrders({ status: 'Disputed', page: p, pageSize: ps })),
    []
  );

  return (
    <div className="tf-card tf-split">
      <div className="tf-toolbar">
        <p className="tf-toolbar-note">
          A disputed order is on hold and the tailor's advance waits. Settle it with a refund, rework, completion or by
          resuming where it stopped.
        </p>
        <ExportButtons
          filename="tailorfit-disputed-orders"
          columns={DISPUTE_COLUMNS}
          loadRows={loadAllForExport}
          disabled={loading}
          count={result?.total ?? 0}
        />
        <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} disputed</span>
      </div>

      {loading ? (
        <div className="tf-inline-state" aria-live="polite">
          <RingTLoader size={40} />
          <p>Loading disputes…</p>
        </div>
      ) : error ? (
        <div className="tf-inline-state" role="alert">
          <p>{error}</p>
          <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
            Retry
          </button>
        </div>
      ) : !result || result.items.length === 0 ? (
        <p className="tf-empty">No disputed orders. Nice.</p>
      ) : (
        <div className="tf-table-wrap">
          <table className="tf-table">
            <thead>
              <tr>
                <th>Order</th>
                <th>Stopped at</th>
                <th>Customer</th>
                <th>Tailor</th>
                <th>Customer pays</th>
                <th>Disputed</th>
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
                    <span className="tf-mono">{order.orderId}</span>
                    <div className="tf-muted">{order.title}</div>
                  </td>
                  <td>{order.statusBeforeDispute ? statusLabel(order.statusBeforeDispute) : '—'}</td>
                  <td>{partyName(order.customer)}</td>
                  <td>{partyName(order.tailor)}</td>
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
  );
}
