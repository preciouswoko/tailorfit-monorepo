import { useState } from 'react';
import { UserDirectory } from './UserDirectory';
import { KycQueue } from './KycQueue';

type Tab = 'directory' | 'kyc';

export function UsersPage() {
  const [tab, setTab] = useState<Tab>('directory');

  return (
    <section>
      <div className="tf-tabs" role="tablist" aria-label="Users and KYC">
        <button
          role="tab"
          type="button"
          aria-selected={tab === 'directory'}
          className={`tf-tab${tab === 'directory' ? ' is-active' : ''}`}
          onClick={() => setTab('directory')}
        >
          Directory
        </button>
        <button
          role="tab"
          type="button"
          aria-selected={tab === 'kyc'}
          className={`tf-tab${tab === 'kyc' ? ' is-active' : ''}`}
          onClick={() => setTab('kyc')}
        >
          KYC queue
        </button>
      </div>

      {tab === 'directory' ? <UserDirectory /> : <KycQueue />}
    </section>
  );
}
