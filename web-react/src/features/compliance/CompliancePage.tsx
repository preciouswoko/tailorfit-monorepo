import { useSearchParams } from 'react-router-dom';
import { Blacklist } from './Blacklist';
import { GuarantorChecks } from './GuarantorChecks';
import { SecurityAlerts } from './SecurityAlerts';

type Tab = 'guarantors' | 'blacklist' | 'alerts';

const TABS: Array<{ id: Tab; label: string }> = [
  { id: 'guarantors', label: 'Guarantor checks' },
  { id: 'blacklist', label: 'Blacklist' },
  { id: 'alerts', label: 'Security alerts' },
];

function isTab(value: string | null): value is Tab {
  return value === 'guarantors' || value === 'blacklist' || value === 'alerts';
}

export function CompliancePage() {
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab');
  const tab: Tab = isTab(requested) ? requested : 'guarantors';
  const userId = params.get('userId') ?? '';

  const changeTab = (next: Tab) => {
    const updated = new URLSearchParams(params);
    updated.set('tab', next);
    setParams(updated, { replace: true });
  };

  return (
    <section>
      <div className="tf-tabs" role="tablist" aria-label="Risk and compliance">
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

      {tab === 'guarantors' && <GuarantorChecks />}
      {tab === 'blacklist' && <Blacklist />}
      {tab === 'alerts' && <SecurityAlerts key={userId} initialUserId={userId} />}
    </section>
  );
}
