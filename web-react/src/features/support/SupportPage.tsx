import { useSearchParams } from 'react-router-dom';
import { DisputeQueue } from './DisputeQueue';
import { TicketQueue } from './TicketQueue';

type Tab = 'tickets' | 'disputes';

const TABS: Array<{ id: Tab; label: string }> = [
  { id: 'tickets', label: 'Tickets' },
  { id: 'disputes', label: 'Disputed orders' },
];

/** One desk for problems from customers, tailors and riders: their tickets, and orders paused by a dispute. */
export function SupportPage() {
  const [params, setParams] = useSearchParams();
  const tab: Tab = params.get('tab') === 'disputes' ? 'disputes' : 'tickets';

  const changeTab = (next: Tab) => {
    const updated = new URLSearchParams();
    updated.set('tab', next);
    setParams(updated, { replace: true });
  };

  return (
    <section className="tf-stack">
      <div className="tf-tabs" role="tablist" aria-label="Support and disputes">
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

      {tab === 'tickets' ? <TicketQueue /> : <DisputeQueue />}
    </section>
  );
}
