import { useCallback, useEffect, useState } from 'react';
import { RingTLoader } from '../../components/RingTLoader';
import { fetchTailorDebtors, type TailorDebtor } from '../../shared/api/tailorDebts';
import { errorText, formatDate, formatMinor } from './format';
import { TailorDebtPanel } from './TailorDebtPanel';

/** Tailors who owe TailorFit money, largest first, with what they owe and the ways to settle it. */
export function TailorDebtors() {
  const [debtors, setDebtors] = useState<TailorDebtor[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setDebtors(await fetchTailorDebtors());
    } catch (err) {
      setError(errorText(err, 'Could not load the tailors who owe money.'));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  return (
    <div className="tf-stack">
      <div className="tf-card tf-form-stack">
        <h3 className="tf-panel-heading">Tailors who owe TailorFit</h3>
        <p className="tf-muted">
          What they owe is kept back from their next payouts. When there are none, they get a reminder to pay by bank
          transfer every 14 days, and they can't delete their account until it is settled.
        </p>
        {error ? (
          <div className="tf-inline-state" role="alert">
            <p>{error}</p>
            <button className="tf-button tf-button-inline" type="button" onClick={() => void load()}>
              Retry
            </button>
          </div>
        ) : !debtors ? (
          <div className="tf-inline-state">
            <RingTLoader size={32} />
          </div>
        ) : debtors.length === 0 ? (
          <p className="tf-empty">No tailor owes anything.</p>
        ) : (
          <div className="tf-table-wrap">
            <table className="tf-table">
              <thead>
                <tr>
                  <th>Tailor</th>
                  <th>Owes</th>
                  <th>Last change</th>
                  <th>Last reminded</th>
                </tr>
              </thead>
              <tbody>
                {debtors.map((debtor) => (
                  <tr key={debtor.tailorUserId}>
                    <td>
                      <button className="tf-link-button" type="button" onClick={() => setSelected(debtor.tailorUserId)}>
                        {debtor.fullName ?? debtor.tailorUserId}
                      </button>
                    </td>
                    <td>{formatMinor(debtor.owedMinor)}</td>
                    <td>{formatDate(debtor.lastMovementAtUtc)}</td>
                    <td>{debtor.lastRemindedAtUtc ? formatDate(debtor.lastRemindedAtUtc) : 'Not yet'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {selected && (
        <div className="tf-card">
          <TailorDebtPanel key={selected} tailorUserId={selected} onChanged={() => void load()} />
        </div>
      )}
    </div>
  );
}
