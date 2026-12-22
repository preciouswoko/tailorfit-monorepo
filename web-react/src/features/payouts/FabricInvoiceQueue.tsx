import { useCallback, useEffect, useRef, useState } from 'react';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import { FABRIC_INVOICE_STATUSES, fetchFabricInvoices, type FabricInvoice } from '../../shared/api/fabricInvoices';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { FabricInvoicePanel } from './FabricInvoicePanel';
import { invoiceChipClass, invoiceStatusLabel } from './fabricCustody';
import { errorText, formatDate, formatMinor } from './format';
import { RaiseFabricInvoicePanel } from './RaiseFabricInvoicePanel';
import { Pager, useDebouncedValue } from './shared';

const PAGE_SIZE = 20;

const FABRIC_INVOICE_COLUMNS: CsvColumn<FabricInvoice>[] = [
  { header: 'Invoice ID', value: (i) => i.invoiceId },
  { header: 'Order ID', value: (i) => i.orderId },
  { header: 'Liable Party', value: (i) => i.liableParty },
  { header: 'User ID', value: (i) => i.userId },
  { header: 'Amount', value: (i) => formatMinor(i.amountMinor, i.currency) },
  { header: 'Paid', value: (i) => formatMinor(i.paidMinor, i.currency) },
  { header: 'Outstanding', value: (i) => formatMinor(i.outstandingMinor, i.currency) },
  { header: 'Currency', value: (i) => i.currency },
  { header: 'Status', value: (i) => invoiceStatusLabel(i) },
  { header: 'Due (UTC)', value: (i) => i.dueAtUtc },
];

type Panel = { kind: 'raise' } | { kind: 'invoice'; invoice: FabricInvoice } | null;

/**
 * Fabric damage invoices to the tailor or rider at fault under the fabric liability agreement. Admins raise one on a
 * disputed order, record the bank transfers that pay it, or waive what is left. They are never taken from payouts.
 */
export function FabricInvoiceQueue() {
  const [status, setStatus] = useState('Unpaid');
  const [orderId, setOrderId] = useState('');
  const [userId, setUserId] = useState('');
  const debouncedOrderId = useDebouncedValue(orderId.trim());
  const debouncedUserId = useDebouncedValue(userId.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<FabricInvoice> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchFabricInvoices({
        status: status === 'All' ? undefined : status,
        orderId: debouncedOrderId || undefined,
        userId: debouncedUserId || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load fabric invoices.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [status, debouncedOrderId, debouncedUserId, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedOrderId, debouncedUserId]);

  useEffect(() => {
    void load();
  }, [load]);

  const saved = (invoice: FabricInvoice, message: string) => {
    setNotice(message);
    setPanel({ kind: 'invoice', invoice });
    void load();
  };

  const isSelected = (invoice: FabricInvoice) =>
    panel?.kind === 'invoice' && panel.invoice.invoiceId === invoice.invoiceId;

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchFabricInvoices({
          status: status === 'All' ? undefined : status,
          orderId: debouncedOrderId || undefined,
          userId: debouncedUserId || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [status, debouncedOrderId, debouncedUserId]
  );

  return (
    <div className={`tf-split${panel ? ' has-panel' : ''}`}>
      <div className="tf-card">
        <div className="tf-toolbar">
          <label className="tf-field tf-field-inline">
            <span>Status</span>
            <select
              className="tf-select"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value);
                setPage(1);
              }}
            >
              <option value="All">All</option>
              {FABRIC_INVOICE_STATUSES.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-grow">
            <span>Order id</span>
            <input
              className="tf-input"
              value={orderId}
              onChange={(event) => {
                setOrderId(event.target.value);
              }}
              placeholder="Filter by one order"
            />
          </label>
          <label className="tf-field tf-field-grow">
            <span>Tailor or rider user id</span>
            <input
              className="tf-input"
              value={userId}
              onChange={(event) => {
                setUserId(event.target.value);
              }}
              placeholder="Filter by one person"
            />
          </label>
          <button
            className="tf-button tf-button-inline"
            type="button"
            onClick={() => {
              setPanel({ kind: 'raise' });
              setNotice(null);
            }}
          >
            Raise invoice
          </button>
          <ExportButtons
            filename="tailorfit-fabric-invoices"
            columns={FABRIC_INVOICE_COLUMNS}
            loadRows={loadAllForExport}
            disabled={loading}
            count={result?.total ?? 0}
          />
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} invoices</span>
        </div>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading fabric invoices…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No fabric invoices match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Invoice</th>
                  <th>Order</th>
                  <th>Owed by</th>
                  <th>Amount</th>
                  <th>Still owed</th>
                  <th>Status</th>
                  <th>Due</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((invoice) => (
                  <tr
                    key={invoice.invoiceId}
                    className={isSelected(invoice) ? 'is-selected' : undefined}
                    tabIndex={0}
                    onClick={() => setPanel({ kind: 'invoice', invoice })}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        setPanel({ kind: 'invoice', invoice });
                      }
                    }}
                  >
                    <td className="tf-mono">{invoice.invoiceId}</td>
                    <td className="tf-mono">{invoice.orderId}</td>
                    <td>
                      {invoice.liableParty}
                      <div className="tf-field-hint tf-mono">{invoice.userId}</div>
                    </td>
                    <td>{formatMinor(invoice.amountMinor, invoice.currency)}</td>
                    <td>{formatMinor(invoice.outstandingMinor, invoice.currency)}</td>
                    <td>
                      <span className={invoiceChipClass(invoice)}>{invoiceStatusLabel(invoice)}</span>
                    </td>
                    <td>{formatDate(invoice.dueAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>

      {panel?.kind === 'raise' && <RaiseFabricInvoicePanel onClose={() => setPanel(null)} onSaved={saved} />}
      {panel?.kind === 'invoice' && (
        <FabricInvoicePanel
          key={`${panel.invoice.invoiceId}-${panel.invoice.status}-${panel.invoice.paidMinor}`}
          invoice={panel.invoice}
          onClose={() => setPanel(null)}
          onSaved={saved}
        />
      )}
    </div>
  );
}
