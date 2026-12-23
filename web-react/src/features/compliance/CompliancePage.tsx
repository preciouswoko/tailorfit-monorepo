import { useSearchParams } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { Blacklist } from './Blacklist';
import { GuarantorChecks } from './GuarantorChecks';
import { SecurityAlerts } from './SecurityAlerts';

type Tab = 'guarantors' | 'blacklist' | 'alerts';

const TABS: Array<{ id: Tab; label: string; permission: string }> = [
  { id: 'guarantors', label: 'Guarantor checks', permission: 'users_kyc' },
  { id: 'blacklist', label: 'Blacklist', permission: 'compliance' },
  { id: 'alerts', label: 'Security alerts', permission: 'compliance' },
];

export function CompliancePage() {
  const [params, setParams] = useSearchParams();
  const { hasPermission } = useAuth();
  const tabs = TABS.filter((item) => hasPermission(item.permission));
  const tab = (tabs.find((item) => item.id === params.get('tab')) ?? tabs[0]).id;
  const userId = params.get('userId') ?? '';

  const changeTab = (next: Tab) => {
    const updated = new URLSearchParams(params);
    updated.set('tab', next);
    setParams(updated, { replace: true });
  };

  return (
    <section>
      <div className="tf-tabs" role="tablist" aria-label="Risk and compliance">
        {tabs.map((item) => (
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
