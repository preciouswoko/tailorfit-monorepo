import type { PagedResponse } from '../api/client';

export interface CsvColumn<T> {
  header: string;
  value: (row: T) => unknown;
}

const FORMULA_PREFIX = /^[=+@\t\r]/;
const PLAIN_NEGATIVE_NUMBER = /^-\d+(\.\d+)?$/;

function stringifyValue(raw: unknown): string {
  if (raw === null || raw === undefined) return '';
  if (raw instanceof Date) return raw.toISOString();
  if (typeof raw === 'boolean') return raw ? 'Yes' : 'No';
  if (typeof raw === 'object') return JSON.stringify(raw);
  return String(raw);
}

/**
 * Formats a single CSV cell according to RFC 4180 and neutralises spreadsheet
 * formula injection while keeping plain negative numbers intact.
 */
export function formatCsvCell(raw: unknown): string {
  let text = stringifyValue(raw);
  if (
    FORMULA_PREFIX.test(text) ||
    (text.startsWith('-') && !PLAIN_NEGATIVE_NUMBER.test(text))
  ) {
    text = `'${text}`;
  }
  if (/[",\r\n]/.test(text)) {
    return `"${text.replace(/"/g, '""')}"`;
  }
  return text;
}

/** Builds a UTF-8 BOM-prefixed CSV string so Excel opens Naira (₦) and UTF-8 cleanly. */
export function buildCsv<T>(columns: CsvColumn<T>[], rows: T[]): string {
  const headerLine = columns.map((col) => formatCsvCell(col.header)).join(',');
  const dataLines = rows.map((row) =>
    columns.map((col) => formatCsvCell(col.value(row))).join(',')
  );
  return `\uFEFF${[headerLine, ...dataLines].join('\r\n')}\r\n`;
}

export function exportDateStamp(date = new Date()): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

function triggerFileDownload(content: string, filename: string, mimeType: string): void {
  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  link.style.display = 'none';
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function downloadCsv<T>(baseName: string, columns: CsvColumn<T>[], rows: T[]): void {
  const csv = buildCsv(columns, rows);
  triggerFileDownload(csv, `${baseName}-${exportDateStamp()}.csv`, 'text/csv;charset=utf-8;');
}

export function downloadJson<T>(baseName: string, rows: T[]): void {
  const json = JSON.stringify(rows, null, 2);
  triggerFileDownload(json, `${baseName}-${exportDateStamp()}.json`, 'application/json;charset=utf-8;');
}

/** The most rows one export holds, so exports stay fast and never overload the API. */
export const EXPORT_MAX_ROWS = 1000;

/** Fetches all matching pages for the current filter set, up to maxRows. */
export async function fetchAllPages<T>(
  fetchPage: (page: number, pageSize: number) => Promise<PagedResponse<T>>,
  maxRows = EXPORT_MAX_ROWS
): Promise<T[]> {
  const first = await fetchPage(1, 50);
  // The API may return smaller pages than asked for (PageRequest.MaxPageSize).
  const pageSize = Math.max(1, first.pageSize || 50);
  const items = [...first.items];
  const totalPages = Math.min(
    Math.ceil(first.total / pageSize),
    Math.ceil(maxRows / pageSize)
  );
  for (let page = 2; page <= totalPages; page++) {
    const next = await fetchPage(page, pageSize);
    items.push(...next.items);
    if (next.items.length === 0) break;
  }
  return items.slice(0, maxRows);
}
