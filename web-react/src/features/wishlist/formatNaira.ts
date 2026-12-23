/** Kobo to naira, showing kobo only when there is some: 4500000 is ₦45,000 and 4500050 is ₦45,000.50. */
export function formatNaira(minorUnits: number): string {
  const hasKobo = minorUnits % 100 !== 0;
  const amount = (minorUnits / 100).toLocaleString('en-NG', {
    minimumFractionDigits: hasKobo ? 2 : 0,
    maximumFractionDigits: 2,
  });
  return `₦${amount}`;
}
