import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import { fetchAuditEntries, type AuditEntry } from '../../shared/api/client';
import { BROADCAST_BODY_MAX, BROADCAST_TITLE_MAX, sendBroadcast, type BroadcastTarget } from '../../shared/api/money';
import { errorText, formatDate } from '../payouts/format';

/** AuditActions.NotificationBroadcast on the API. */
const BROADCAST_ACTION = 'notification.broadcast';

const TARGETS: Array<{ value: BroadcastTarget; label: string }> = [
  { value: 'All', label: 'Everyone (customers, tailors, riders and admins)' },
  { value: 'Customer', label: 'Customers only' },
  { value: 'Tailor', label: 'Tailors only' },
  { value: 'Rider', label: 'Riders only' },
  { value: 'Admin', label: 'Admins only' },
];

/** Reads the audit entry's details, written as "role=Rider; email=no; title=...". The body is never logged. */
function describe(entry: AuditEntry): { title: string; email: boolean } {
  const titleAt = entry.details.indexOf('title=');
  return {
    title: titleAt >= 0 ? entry.details.slice(titleAt + 'title='.length) : entry.details,
    email: /email=yes/.test(entry.details),
  };
}

export function BroadcastPage() {
  const [target, setTarget] = useState<BroadcastTarget>('All');
  const [sendEmail, setSendEmail] = useState(false);
  const [title, setTitle] = useState('');
  const [body, setBody] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [log, setLog] = useState<AuditEntry[] | null>(null);
  const [logLoading, setLogLoading] = useState(true);
  const [logError, setLogError] = useState<string | null>(null);

  const loadLog = useCallback(async () => {
    setLogLoading(true);
    setLogError(null);
    try {
      setLog((await fetchAuditEntries({ action: BROADCAST_ACTION, page: 1, pageSize: 20 })).items);
    } catch (err) {
      setLogError(errorText(err, 'Could not load recent broadcasts.'));
    } finally {
      setLogLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadLog();
  }, [loadLog]);

  const canReview = title.trim().length > 0 && body.trim().length > 0 && !busy;
  const audience = TARGETS.find((t) => t.value === target)?.label ?? target;

  const send = async () => {
    setBusy(true);
    setError(null);
    try {
      const result = await sendBroadcast({ targetRole: target, title: title.trim(), body: body.trim(), sendEmail });
      setNotice(`Sent "${result.title}" to ${audience.toLowerCase()}${result.sendEmail ? ', with email' : ''}.`);
      setTitle('');
      setBody('');
      setSendEmail(false);
      setConfirming(false);
      void loadLog();
    } catch (err) {
      setError(errorText(err, 'The broadcast could not be sent.'));
      setConfirming(false);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="tf-overview-grid">
      <article className="tf-card tf-form-stack">
        <div className="tf-section-head">
          <h3>Send a notification</h3>
        </div>
        <p className="tf-muted">
          It appears straight away in the bell of everyone in the audience, and as a push notification on their phones.
        </p>

        {notice && (
          <div className="tf-notice" role="status">
            {notice}
          </div>
        )}

        <label className="tf-field">
          <span>Audience</span>
          <select
            className="tf-select"
            value={target}
            onChange={(event) => setTarget(event.target.value as BroadcastTarget)}
            disabled={busy || confirming}
          >
            {TARGETS.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </select>
        </label>

        <label className="tf-check-row">
          <input
            type="checkbox"
            checked={sendEmail}
            onChange={(event) => setSendEmail(event.target.checked)}
            disabled={busy || confirming}
          />
          <span>Also send it by email</span>
        </label>

        <label className="tf-field">
          <span>Title</span>
          <input
            className="tf-input"
            maxLength={BROADCAST_TITLE_MAX}
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            disabled={busy || confirming}
          />
        </label>
        <div className="tf-field-hint">
          {title.trim().length}/{BROADCAST_TITLE_MAX} characters
        </div>

        <label className="tf-field">
          <span>Message</span>
          <textarea
            className="tf-textarea"
            maxLength={BROADCAST_BODY_MAX}
            value={body}
            onChange={(event) => setBody(event.target.value)}
            rows={5}
            disabled={busy || confirming}
          />
        </label>
        <div className="tf-field-hint">
          {body.trim().length}/{BROADCAST_BODY_MAX} characters. Don't include personal details: the message goes to
          everyone in the audience.
        </div>

        {confirming ? (
          <div className="tf-confirm" role="group" aria-label="Confirm broadcast">
            <p>
              Send <strong>{title.trim()}</strong> to {audience.toLowerCase()}
              {sendEmail ? ' by push, in-app and email' : ' by push and in-app'}? It can't be recalled.
            </p>
            <div className="tf-decision-buttons">
              <button className="tf-button tf-button-inline" type="button" disabled={busy} onClick={() => void send()}>
                {busy ? 'Sending…' : 'Send now'}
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
          <div className="tf-decision-buttons">
            <button
              className="tf-button tf-button-inline"
              type="button"
              disabled={!canReview}
              onClick={() => {
                setError(null);
                setNotice(null);
                setConfirming(true);
              }}
            >
              Review and send
            </button>
          </div>
        )}

        {error && (
          <p className="tf-form-error" role="alert">
            {error}
          </p>
        )}
      </article>

      <article className="tf-card tf-form-stack">
        <div className="tf-section-head">
          <h3>Recent broadcasts</h3>
          <button className="tf-link-button" type="button" onClick={() => void loadLog()} disabled={logLoading}>
            Refresh
          </button>
        </div>
        {logLoading && !log ? (
          <div className="tf-inline-state" aria-live="polite">
            <RingTLoader size={40} />
            <p>Loading recent broadcasts…</p>
          </div>
        ) : logError ? (
          <div className="tf-inline-state" role="alert">
            <p>{logError}</p>
          </div>
        ) : !log || log.length === 0 ? (
          <p className="tf-empty">Nothing has been broadcast yet.</p>
        ) : (
          <ul className="tf-plain-list tf-broadcast-log">
            {log.map((entry) => {
              const item = describe(entry);
              return (
                <li key={entry.id} className="tf-mini">
                  <div className="tf-mini-heading">{item.title}</div>
                  <div className="tf-muted">
                    To {entry.subjectId}
                    {item.email ? ' · with email' : ''} · {formatDate(entry.createdAtUtc)} by{' '}
                    <span className="tf-mono">{entry.actorUserId}</span>
                  </div>
                </li>
              );
            })}
          </ul>
        )}
        <p className="tf-muted">Message text isn't kept in the audit log, only who sent what title to whom.</p>
      </article>
    </div>
  );
}
