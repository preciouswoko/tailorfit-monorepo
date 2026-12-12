import { useEffect, useState } from 'react';
import { errorText } from './format';

export function Pager({
  page,
  total,
  pageSize,
  loading,
  onChange,
}: {
  page: number;
  total: number;
  pageSize: number;
  loading: boolean;
  onChange: (page: number) => void;
}) {
  const lastPage = Math.max(1, Math.ceil(total / pageSize));
  return (
    <div className="tf-pager">
      <button
        className="tf-button tf-button-secondary tf-button-inline"
        type="button"
        disabled={page <= 1 || loading}
        onClick={() => onChange(Math.max(1, page - 1))}
      >
        Previous
      </button>
      <span>
        Page {page} of {lastPage}
      </span>
      <button
        className="tf-button tf-button-secondary tf-button-inline"
        type="button"
        disabled={page >= lastPage || loading}
        onClick={() => onChange(page + 1)}
      >
        Next
      </button>
    </div>
  );
}

/**
 * A money action that needs a written reason and a second click to confirm. The reason is audit-logged by the API.
 */
export function ReasonAction({
  label,
  confirmText,
  maxLength,
  danger = false,
  disabled = false,
  placeholder,
  fieldLabel = 'Reason (required)',
  onConfirm,
}: {
  label: string;
  confirmText: string;
  maxLength: number;
  danger?: boolean;
  disabled?: boolean;
  placeholder?: string;
  fieldLabel?: string;
  onConfirm: (reason: string) => Promise<void>;
}) {
  const [reason, setReason] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const trimmed = reason.trim();
  const buttonClass = `tf-button tf-button-inline${danger ? ' tf-button-danger' : ''}`;

  const run = async () => {
    setBusy(true);
    setError(null);
    try {
      await onConfirm(trimmed);
    } catch (err) {
      setError(errorText(err, 'That did not work. Please try again.'));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="tf-decision">
      {confirming ? (
        <div className="tf-confirm" role="group" aria-label={`Confirm ${label.toLowerCase()}`}>
          <p>{confirmText}</p>
          <div className="tf-decision-buttons">
            <button className={buttonClass} type="button" disabled={busy} onClick={() => void run()}>
              {busy ? 'Saving…' : `Confirm ${label.toLowerCase()}`}
            </button>
            <button
              className="tf-button tf-button-secondary tf-button-inline"
              type="button"
              disabled={busy}
              onClick={() => setConfirming(false)}
            >
              Back
            </button>
          </div>
        </div>
      ) : (
        <>
          <label className="tf-field">
            <span>{fieldLabel}</span>
            <textarea
              className="tf-textarea"
              maxLength={maxLength}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
              placeholder={placeholder}
              rows={3}
            />
          </label>
          <div className="tf-field-hint">
            {trimmed.length}/{maxLength} characters
          </div>
          <div className="tf-decision-buttons">
            <button
              className={buttonClass}
              type="button"
              disabled={disabled || trimmed.length === 0}
              onClick={() => {
                setError(null);
                setConfirming(true);
              }}
            >
              {label}
            </button>
          </div>
        </>
      )}
      {error && (
        <p className="tf-form-error" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}

/** The value once it has stopped changing for a moment, so typing in a filter doesn't call the API per key. */
export function useDebouncedValue<T>(value: T, delayMs = 300): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);
  return debounced;
}
