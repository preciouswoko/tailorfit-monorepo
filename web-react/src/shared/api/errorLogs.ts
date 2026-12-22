import { apiRequest, queryString, type PagedResponse } from './client';

export interface SystemErrorLogEntry {
  id: string;
  occurredAtUtc: string;
  source: string;
  severity: string;
  statusCode: number | null;
  method: string | null;
  route: string | null;
  errorType: string | null;
  message: string;
  traceId: string | null;
  userId: string | null;
  userEmail: string | null;
  userRole: string | null;
  platform: string | null;
  appVersion: string | null;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
}

export interface SystemErrorSummary {
  last24Hours: number;
  unresolved: number;
  serverErrors24h: number;
  authErrors24h: number;
  affectedUsers24h: number;
}

export interface ErrorLogsQuery {
  source?: string;
  search?: string;
  statusCode?: number;
  unresolvedOnly?: boolean;
  page?: number;
  pageSize?: number;
}

export function fetchSystemErrorLogs(query: ErrorLogsQuery): Promise<PagedResponse<SystemErrorLogEntry>> {
  return apiRequest<PagedResponse<SystemErrorLogEntry>>(
    `/api/admin/error-logs${queryString({
      source: query.source,
      search: query.search,
      statusCode: query.statusCode,
      unresolvedOnly: query.unresolvedOnly ? 'true' : undefined,
      page: query.page,
      pageSize: query.pageSize,
    })}`
  );
}

export function fetchSystemErrorSummary(): Promise<SystemErrorSummary> {
  return apiRequest<SystemErrorSummary>('/api/admin/error-logs/summary');
}

export function resolveSystemErrorLog(errorLogId: string): Promise<void> {
  return apiRequest<void>(`/api/admin/error-logs/${encodeURIComponent(errorLogId)}/resolve`, {
    method: 'POST',
  });
}
