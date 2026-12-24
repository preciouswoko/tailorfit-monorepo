import { useState } from 'react';
import { confirmScanFault, SCAN_FAULT_REASON_MAX } from '../../shared/api/orders';
import { formatDate, formatMinor } from '../payouts/format';
import { ReasonAction } from '../payouts/shared';

const MEASUREMENTS: Record<string, string> = {
  chestCm: 'Chest',
  waistCm: 'Waist',
  hipsCm: 'Hips',
  shoulderCm: 'Shoulder',
  sleeveCm: 'Sleeve',
  neckCm: 'Neck',
  bicepCm: 'Bicep',
  wristCm: 'Wrist',
  backLengthCm: 'Back length',
  topLengthCm: 'Top length',
  inseamCm: 'Inseam',
  outseamCm: 'Outseam',
  thighCm: 'Thigh',
  kneeCm: 'Knee',
  ankleCm: 'Ankle',
};

/** For a remake of an order made from a body scan: an admin shows the scan was wrong, and TailorFit pays the trips. */
export function ScanFaultCard({
  orderId,
  currency,
  scanFaultAtUtc,
  onChanged,
}: {
  orderId: string;
  currency: string;
  scanFaultAtUtc: string | null;
  onChanged: () => void;
}) {
  const [measurement, setMeasurement] = useState('waistCm');
  const [actual, setActual] = useState('');
  const [notice, setNotice] = useState<string | null>(null);
  const actualCm = Number(actual);
  const valid = actual.trim() !== '' && actualCm >= 1 && actualCm <= 300;

  return (
    <div className="tf-card tf-form-stack">
      <h3 className="tf-panel-heading">Was the body scan wrong?</h3>
      {notice && (
        <div className="tf-notice" role="status">
          {notice}
        </div>
      )}
      {scanFaultAtUtc ? (
        <p>Yes, confirmed {formatDate(scanFaultAtUtc)}. TailorFit pays the rider trips for this order's remakes.</p>
      ) : (
        <>
          <p className="tf-muted">
            This order was made from a body scan. Enter one true body measurement. If the scan was too far off, TailorFit pays
            the remake's rider trips instead of the tailor. First check that the garment matches the scan's numbers: if it
            doesn't, the tailor's sewing may be the cause.
          </p>
          <label className="tf-field">
            <span>Measurement</span>
            <select className="tf-input" value={measurement} onChange={(event) => setMeasurement(event.target.value)}>
              {Object.entries(MEASUREMENTS).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </select>
          </label>
          <label className="tf-field">
            <span>True size in cm</span>
            <input
              className="tf-input"
              type="number"
              min={1}
              max={300}
              step={0.1}
              value={actual}
              onChange={(event) => setActual(event.target.value)}
            />
          </label>
          <ReasonAction
            label="The scan was wrong"
            maxLength={SCAN_FAULT_REASON_MAX}
            disabled={!valid}
            placeholder="What you checked, for example: the tailor's photo shows the garment matches the scan."
            confirmText="Make TailorFit pay the rider trips for this order's remakes? This can't be undone here."
            onConfirm={async (reason) => {
              const result = await confirmScanFault(orderId, measurement, actualCm, reason);
              setNotice(
                `The scan was ${result.offByCm} cm off.` +
                  (result.givenBackMinor > 0 ? ` ${formatMinor(result.givenBackMinor, currency)} was given back to the tailor.` : ''),
              );
              onChanged();
            }}
          />
        </>
      )}
    </div>
  );
}
