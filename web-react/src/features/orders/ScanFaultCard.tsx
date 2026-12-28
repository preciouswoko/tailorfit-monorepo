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
  stomachCm: 'Stomach',
  lowerWaistCm: 'Lower waist',
  highHipCm: 'High hip',
  underbustCm: 'Underbust',
  halfLengthCm: 'Half length',
  shoulderToBustCm: 'Shoulder to bust',
  shoulderToUnderbustCm: 'Shoulder to underbust',
  bustSpanCm: 'Bust span',
  acrossChestCm: 'Across chest',
  acrossBackCm: 'Across back',
  armholeCm: 'Armhole',
  headCm: 'Head',
  elbowCm: 'Elbow',
  forearmCm: 'Forearm',
  elbowLengthCm: 'Shoulder to elbow',
  crotchDepthCm: 'Crotch depth',
  crotchLengthCm: 'Crotch length',
  kneeLengthCm: 'Waist to knee',
  calfCm: 'Calf',
};

/** For a remake of an order made from a body scan: an admin shows the scan was wrong, and TailorFit pays the trips. */
export function ScanFaultCard({
  orderId,
  currency,
  scanned,
  scanFaultAtUtc,
  onChanged,
}: {
  orderId: string;
  currency: string;
  /** What the scan gave, in centimetres, by measurement name. */
  scanned: Record<string, number | null>;
  scanFaultAtUtc: string | null;
  onChanged: () => void;
}) {
  const options = Object.entries(MEASUREMENTS).filter(([name]) => scanned[name] != null);
  const [measurement, setMeasurement] = useState(scanned.waistCm != null ? 'waistCm' : (options[0]?.[0] ?? ''));
  const [actual, setActual] = useState('');
  const [notice, setNotice] = useState<string | null>(null);
  const actualCm = Number(actual);
  const valid = measurement !== '' && actual.trim() !== '' && actualCm >= 1 && actualCm <= 300;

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
              {options.map(([value, label]) => (
                <option key={value} value={value}>
                  {label}: the scan gave {scanned[value]} cm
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
            confirmText={`${MEASUREMENTS[measurement]}: the scan gave ${scanned[measurement]} cm and the true size is ${actualCm} cm. Make TailorFit pay the rider trips for this order's remakes? This can't be undone here.`}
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
