import { useState } from 'react';
import { UserDirectory } from './UserDirectory';
import { CustomerKycQueue } from './CustomerKycQueue';
import { KycQueue } from './KycQueue';
import { RiderKycQueue } from './RiderKycQueue';

type Tab = 'directory' | 'customer-kyc' | 'kyc' | 'rider-kyc';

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
          aria-selected={tab === 'customer-kyc'}
          className={`tf-tab${tab === 'customer-kyc' ? ' is-active' : ''}`}
          onClick={() => setTab('customer-kyc')}
        >
          Customer KYC
        </button>
        <button
          role="tab"
          type="button"
          aria-selected={tab === 'kyc'}
          className={`tf-tab${tab === 'kyc' ? ' is-active' : ''}`}
          onClick={() => setTab('kyc')}
        >
          Tailor KYC
        </button>
        <button
          role="tab"
          type="button"
          aria-selected={tab === 'rider-kyc'}
          className={`tf-tab${tab === 'rider-kyc' ? ' is-active' : ''}`}
          onClick={() => setTab('rider-kyc')}
        >
          Rider KYC
        </button>
      </div>

      {tab === 'directory' ? (
        <UserDirectory />
      ) : tab === 'customer-kyc' ? (
        <CustomerKycQueue />
      ) : tab === 'kyc' ? (
        <KycQueue />
      ) : (
        <RiderKycQueue />
      )}
    </section>
  );
}
