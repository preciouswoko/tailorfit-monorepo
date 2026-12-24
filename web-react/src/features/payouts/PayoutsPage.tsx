import { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { fetchMoneySummary, type MoneySummary } from '../../shared/api/money';
import { FabricInvoiceQueue } from './FabricInvoiceQueue';
import { errorText } from './format';
import { MoneySummaryCards } from './MoneySummaryCards';
import { PayoutQueue } from './PayoutQueue';
import { PayoutSettings } from './PayoutSettings';
import { PremiumSettingsPanel } from './PremiumSettingsPanel';
import { PricingRules } from './PricingRules';
import { RefundQueue } from './RefundQueue';
import { TailorDebtors } from './TailorDebtors';
import { TailorMatchingSettingsPanel } from './TailorMatchingSettingsPanel';
import { Vouchers } from './Vouchers';

type Tab = 'payouts' | 'refunds' | 'debts' | 'fabric' | 'pricing' | 'vouchers' | 'premium' | 'matching' | 'settings';

const TABS: Array<{ id: Tab; label: string }> = [
  { id: 'payouts', label: 'Payout queue' },
  { id: 'refunds', label: 'Refunds' },
  { id: 'debts', label: 'Tailor debts' },
  { id: 'fabric', label: 'Fabric invoices' },
  { id: 'pricing', label: 'Pricing rules' },
  { id: 'vouchers', label: 'Vouchers' },
  { id: 'premium', label: 'Premium' },
  { id: 'matching', label: 'Tailor matching' },
  { id: 'settings', label: 'Settings' },
];

function isTab(value: string | null): value is Tab {
  return TABS.some((tab) => tab.id === value);
}

export function PayoutsPage() {
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab');
  const tab: Tab = isTab(requested) ? requested : 'payouts';
  const [summary, setSummary] = useState<MoneySummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadSummary = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setSummary(await fetchMoneySummary());
    } catch (err) {
      setError(errorText(err, 'Could not load the money totals.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadSummary();
  }, [loadSummary]);

  const changeTab = (next: Tab) => {
    const updated = new URLSearchParams(params);
    updated.set('tab', next);
    setParams(updated, { replace: true });
  };

  const changed = () => void loadSummary();

  return (
    <section className="tf-stack">
      <MoneySummaryCards summary={summary} loading={loading} error={error} onRetry={changed} />

      <div className="tf-tabs" role="tablist" aria-label="Escrow, payouts and refunds">
        {TABS.map((item) => (
          <button
            key={item.id}
            role="tab"
            type="button"
            aria-selected={tab === item.id}
            className={`tf-tab${tab === item.id ? ' is-active' : ''}`}
            onClick={() => changeTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>

      {tab === 'payouts' && <PayoutQueue onChanged={changed} />}
      {tab === 'refunds' && <RefundQueue onChanged={changed} />}
      {tab === 'debts' && <TailorDebtors />}
      {tab === 'fabric' && <FabricInvoiceQueue />}
      {tab === 'pricing' && <PricingRules />}
      {tab === 'vouchers' && <Vouchers />}
      {tab === 'premium' && <PremiumSettingsPanel />}
      {tab === 'matching' && <TailorMatchingSettingsPanel />}
      {tab === 'settings' && <PayoutSettings onChanged={changed} />}
    </section>
  );
}
