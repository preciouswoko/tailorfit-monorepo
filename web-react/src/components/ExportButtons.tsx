import { useState } from 'react';
import { downloadCsv, downloadJson, EXPORT_MAX_ROWS, type CsvColumn } from '../shared/utils/exportData';

interface ExportButtonsProps<T> {
  /** Filename stem without extension or date suffix, e.g. "tailorfit-orders". */
  filename: string;
  columns: CsvColumn<T>[];
  /** Provide static rows already in memory, or loadRows for paginated API tables. */
  rows?: T[];
  loadRows?: () => Promise<T[]>;
  disabled?: boolean;
  count?: number;
}

export function ExportButtons<T>({
  filename,
  columns,
  rows,
  loadRows,
  disabled = false,
  count,
}: ExportButtonsProps<T>) {
  const [busy, setBusy] = useState<'csv' | 'json' | null>(null);
  const [exportError, setExportError] = useState<string | null>(null);

  const isEmpty = count !== undefined ? count === 0 : rows !== undefined && rows.length === 0;
  const isDisabled = disabled || isEmpty || busy !== null;

  const runExport = async (format: 'csv' | 'json') => {
    setBusy(format);
    setExportError(null);
    try {
      const data = loadRows ? await loadRows() : (rows ?? []);
      if (format === 'csv') {
        downloadCsv(filename, columns, data);
      } else {
        downloadJson(filename, data);
      }
      if (count !== undefined && data.length < count && data.length >= EXPORT_MAX_ROWS) {
        setExportError(
          `Only the first ${data.length.toLocaleString()} of ${count.toLocaleString()} rows were exported. Narrow the filters to get the rest.`
        );
      }
    } catch (err) {
      setExportError(err instanceof Error ? err.message : 'Export failed.');
    } finally {
      setBusy(null);
    }
  };

  return (
    <div className="tf-export-wrap">
      <div className="tf-export-group" role="group" aria-label="Export data">
        <button
          type="button"
          className="tf-button tf-button-secondary tf-button-export"
          disabled={isDisabled}
          title={isEmpty ? 'No records to export' : 'Download filtered records as Excel-compatible CSV'}
          onClick={() => void runExport('csv')}
        >
          <DownloadIcon />
          <span>{busy === 'csv' ? 'Exporting…' : 'Export CSV'}</span>
        </button>
        <button
          type="button"
          className="tf-button tf-button-secondary tf-button-export tf-button-export-json"
          disabled={isDisabled}
          title={isEmpty ? 'No records to export' : 'Download filtered records as JSON'}
          onClick={() => void runExport('json')}
        >
          <span>{busy === 'json' ? '…' : 'JSON'}</span>
        </button>
      </div>
      {exportError && (
        <span className="tf-export-error" role="alert">
          {exportError}
        </span>
      )}
    </div>
  );
}

function DownloadIcon() {
  return (
    <svg
      width="14"
      height="14"
      viewBox="0 0 16 16"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.7"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d="M8 2.5v7.5" />
      <path d="M5 7.5 8 10.5l3-3" />
      <path d="M2.5 12.5v1h11v-1" />
    </svg>
  );
}
