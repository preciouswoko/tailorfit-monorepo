import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { ExportButtons } from '../../components/ExportButtons';
import { RingTLoader } from '../../components/RingTLoader';
import type { PagedResponse } from '../../shared/api/client';
import {
  fetchTicket,
  fetchTickets,
  resolveTicket,
  TICKET_ACTIONS,
  TICKET_NOTE_MAX,
  TICKET_ROLES,
  TICKET_STATUSES,
  type AdminTicket,
  type TicketAction,
} from '../../shared/api/support';
import { fetchAllPages, type CsvColumn } from '../../shared/utils/exportData';
import { errorText, formatDate } from '../payouts/format';
import { Pager, ReasonAction, useDebouncedValue } from '../payouts/shared';

const PAGE_SIZE = 20;

const TICKET_COLUMNS: CsvColumn<AdminTicket>[] = [
  { header: 'Ticket ID', value: (t) => t.id },
  { header: 'Status', value: (t) => t.status },
  { header: 'Subject', value: (t) => t.subject },
  { header: 'Description', value: (t) => t.description },
  { header: 'Requester Name', value: (t) => t.requester.fullName ?? '' },
  { header: 'Requester Email', value: (t) => t.requester.email ?? '' },
  { header: 'Requester Phone', value: (t) => t.requester.phoneNumber ?? '' },
  { header: 'Requester Role', value: (t) => t.requester.role },
  { header: 'Order ID', value: (t) => t.orderId ?? '' },
  { header: 'Created (UTC)', value: (t) => t.createdAtUtc },
  { header: 'Resolved (UTC)', value: (t) => t.resolvedAtUtc ?? '' },
  { header: 'Resolution Note', value: (t) => t.resolutionNote ?? '' },
];

function ticketChipClass(status: string): string {
  return status === 'Open' ? 'tf-chip tf-chip-warning' : 'tf-chip tf-chip-verified';
}

/**
 * Tickets from customers, tailors and riders in one queue, open ones first. Selecting one shows who raised it, the
 * order it is about, and the resolve form. The selected ticket is kept in the URL (?ticket=) so order pages can link to it.
 */
export function TicketQueue() {
  const [params, setParams] = useSearchParams();
  const selectedId = params.get('ticket');
  const [status, setStatus] = useState('Open');
  const [role, setRole] = useState('All');
  const [search, setSearch] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResponse<AdminTicket> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const requestSeqRef = useRef(0);

  const load = useCallback(async () => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError(null);
    try {
      const data = await fetchTickets({
        status: status === 'All' ? undefined : status,
        role: role === 'All' ? undefined : role,
        search: debouncedSearch || undefined,
        page,
        pageSize: PAGE_SIZE,
      });
      if (seq !== requestSeqRef.current) return;
      setResult(data);
    } catch (err) {
      if (seq !== requestSeqRef.current) return;
      setError(errorText(err, 'Could not load tickets.'));
    } finally {
      if (seq === requestSeqRef.current) setLoading(false);
    }
  }, [status, role, debouncedSearch, page]);

  useEffect(() => {
    setPage(1);
  }, [debouncedSearch]);

  useEffect(() => {
    void load();
  }, [load]);

  const select = (ticketId: string | null) => {
    const updated = new URLSearchParams(params);
    if (ticketId) updated.set('ticket', ticketId);
    else updated.delete('ticket');
    setParams(updated, { replace: true });
  };

  const loadAllForExport = useCallback(
    () =>
      fetchAllPages((p, ps) =>
        fetchTickets({
          status: status === 'All' ? undefined : status,
          role: role === 'All' ? undefined : role,
          search: debouncedSearch || undefined,
          page: p,
          pageSize: ps,
        })
      ),
    [status, role, debouncedSearch]
  );

  return (
    <div className={`tf-split${selectedId ? ' has-panel' : ''}`}>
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
              {TICKET_STATUSES.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field tf-field-inline">
            <span>From</span>
            <select
              className="tf-select"
              value={role}
              onChange={(event) => {
                setRole(event.target.value);
                setPage(1);
              }}
            >
              <option value="All">Everyone</option>
              {TICKET_ROLES.map((option) => (
                <option key={option} value={option}>
                  {option}s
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
              placeholder="Ticket id, subject, or the person's name, email or phone"
            />
          </label>
          <ExportButtons
            filename="tailorfit-support-tickets"
            columns={TICKET_COLUMNS}
            loadRows={loadAllForExport}
            disabled={loading}
            count={result?.total ?? 0}
          />
          <span className="tf-pill tf-toolbar-count">{result?.total ?? 0} tickets</span>
        </div>

        {loading ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading tickets…</p>
          </div>
        ) : error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !result || result.items.length === 0 ? (
          <p className="tf-empty">No tickets match these filters.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Ticket</th>
                  <th>From</th>
                  <th>Order</th>
                  <th>Status</th>
                  <th>Raised</th>
                </tr>
              </thead>
              <tbody>
                {result.items.map((ticket) => (
                  <tr
                    key={ticket.id}
                    className={ticket.id === selectedId ? 'is-selected' : undefined}
                    tabIndex={0}
                    onClick={() => select(ticket.id)}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        select(ticket.id);
                      }
                    }}
                  >
                    <td>
                      <div>{ticket.subject}</div>
                      <div className="tf-muted tf-mono">{ticket.id}</div>
                    </td>
                    <td>
                      <div>{ticket.requester.fullName ?? ticket.requester.userId}</div>
                      <div className="tf-muted">{ticket.requester.role}</div>
                    </td>
                    <td className="tf-mono">{ticket.orderId ?? '—'}</td>
                    <td>
                      <span className={ticketChipClass(ticket.status)}>{ticket.status}</span>
                    </td>
                    <td>{formatDate(ticket.createdAtUtc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <Pager page={page} total={result?.total ?? 0} pageSize={PAGE_SIZE} loading={loading} onChange={setPage} />
      </div>

      {selectedId && (
        <TicketPanel key={selectedId} ticketId={selectedId} onClose={() => select(null)} onResolved={() => void load()} />
      )}
    </div>
  );
}

function TicketPanel({ ticketId, onClose, onResolved }: { ticketId: string; onClose: () => void; onResolved: () => void }) {
  const [ticket, setTicket] = useState<AdminTicket | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [action, setAction] = useState<TicketAction>('GeneralResolve');

  const load = useCallback(async () => {
    setError(null);
    try {
      setTicket(await fetchTicket(ticketId));
    } catch (err) {
      setError(errorText(err, 'Could not load this ticket.'));
    }
  }, [ticketId]);

  useEffect(() => {
    void load();
  }, [load]);

  const actionLabel = TICKET_ACTIONS.find((a) => a.value === action)?.label ?? action;

  return (
    <aside className="tf-card tf-panel tf-form-stack" aria-label="Ticket">
      <div className="tf-section-head">
        <h3>Ticket</h3>
        <button className="tf-link-button" type="button" onClick={onClose}>
          Close
        </button>
      </div>

      {error ? (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      ) : !ticket ? (
        <div className="tf-inline-state">
          <RingTLoader size={32} />
        </div>
      ) : (
        <>
          <div className="tf-detail-title">
            <h4>{ticket.subject}</h4>
            <span className={ticketChipClass(ticket.status)}>{ticket.status}</span>
          </div>
          <p>{ticket.description}</p>

          <dl className="tf-detail-list">
            <dt>Ticket</dt>
            <dd className="tf-mono">{ticket.id}</dd>
            <dt>From</dt>
            <dd>
              <div>
                {ticket.requester.fullName ?? 'Unknown user'} ({ticket.requester.role})
              </div>
              <div className="tf-muted">
                {[ticket.requester.email, ticket.requester.phoneNumber].filter(Boolean).join(' · ') || '—'}
              </div>
            </dd>
            <dt>Order</dt>
            <dd>
              {ticket.orderId ? (
                <Link className="tf-table-link tf-mono" to={`/orders/${encodeURIComponent(ticket.orderId)}`}>
                  {ticket.orderId}
                </Link>
              ) : (
                'Not about an order'
              )}
            </dd>
            <dt>Raised</dt>
            <dd>{formatDate(ticket.createdAtUtc)}</dd>
            {ticket.status === 'Resolved' && (
              <>
                <dt>Resolution</dt>
                <dd>{ticket.resolutionNote}</dd>
                <dt>Resolved</dt>
                <dd>
                  {formatDate(ticket.resolvedAtUtc)}
                  {ticket.resolvedByUserId && <div className="tf-muted tf-mono">{ticket.resolvedByUserId}</div>}
                </dd>
              </>
            )}
          </dl>

          {ticket.status === 'Open' && (
            <>
              <p className="tf-muted">
                Do the fix first (for example a refund or a trip reassignment on the order page), then resolve the ticket
                here. The note goes to {ticket.requester.fullName ?? 'the requester'} in the app and by email.
              </p>
              <label className="tf-field">
                <span>What was done</span>
                <select
                  className="tf-select"
                  value={action}
                  onChange={(event) => setAction(event.target.value as TicketAction)}
                >
                  {TICKET_ACTIONS.map((option) => (
                    <option key={option.value} value={option.value}>
                      {option.label}
                    </option>
                  ))}
                </select>
              </label>
              <ReasonAction
                label="Resolve ticket"
                fieldLabel="Note to the requester (required)"
                maxLength={TICKET_NOTE_MAX}
                placeholder="Your reply to the person who raised it."
                confirmText={`Resolve this ticket as "${actionLabel}" and send your note?`}
                onConfirm={async (note) => {
                  await resolveTicket(ticket.id, action, note);
                  await load();
                  onResolved();
                }}
              />
            </>
          )}
        </>
      )}
    </aside>
  );
}
