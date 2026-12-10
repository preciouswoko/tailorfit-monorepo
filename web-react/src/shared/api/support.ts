import { apiRequest, queryString, type PagedResponse } from './client';

export type TicketStatus = 'Open' | 'Resolved';
export type TicketRole = 'Customer' | 'Tailor' | 'Rider' | 'Admin';

export const TICKET_STATUSES: TicketStatus[] = ['Open', 'Resolved'];
export const TICKET_ROLES: TicketRole[] = ['Customer', 'Tailor', 'Rider'];

/** SupportTicket.MaxResolutionNoteLength on the API. */
export const TICKET_NOTE_MAX = 2000;

/** What support did, as the API accepts it (ResolveTicketRequest.action), with the label the desk shows. */
export const TICKET_ACTIONS = [
  { value: 'GeneralResolve', label: 'Answered or sorted out' },
  { value: 'IssueRefund', label: 'Refund issued' },
  { value: 'ApproveFreeRemake', label: 'Free remake approved' },
  { value: 'ReleaseEscrow', label: 'Escrow released' },
  { value: 'ReassignRider', label: 'Rider reassigned' },
  { value: 'ReassignTailor', label: 'Tailor reassigned' },
  { value: 'UnlockScanQuota', label: 'Scan quota unlocked' },
] as const;

export type TicketAction = (typeof TICKET_ACTIONS)[number]['value'];

export interface TicketRequester {
  userId: string;
  role: TicketRole;
  fullName: string | null;
  email: string | null;
  phoneNumber: string | null;
}

export interface AdminTicket {
  id: string;
  requester: TicketRequester;
  orderId: string | null;
  subject: string;
  description: string;
  status: TicketStatus;
  resolutionNote: string | null;
  createdAtUtc: string;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
}

export interface TicketQuery {
  status?: string;
  role?: string;
  orderId?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export function fetchTickets(query: TicketQuery): Promise<PagedResponse<AdminTicket>> {
  return apiRequest<PagedResponse<AdminTicket>>(`/api/admin/support/tickets${queryString({ ...query })}`);
}

export function fetchTicket(ticketId: string): Promise<AdminTicket> {
  return apiRequest<AdminTicket>(`/api/admin/support/tickets/${encodeURIComponent(ticketId)}`);
}

/** Resolves the ticket and tells the requester in-app and by email. Audit-logged by the API. */
export function resolveTicket(ticketId: string, action: TicketAction, resolutionNote: string): Promise<unknown> {
  return apiRequest(`/api/support/tickets/${encodeURIComponent(ticketId)}/resolve`, {
    method: 'POST',
    body: JSON.stringify({ action, resolutionNote }),
  });
}
