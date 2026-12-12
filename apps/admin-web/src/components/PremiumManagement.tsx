import { useEffect, useState } from 'react';
import type { BrokerCard } from '@greenart/shared-types';
import { api } from '../services/api';

export interface PremiumConfiguration {
  premiumEnabled: boolean;
  premiumCheckoutEnabled: boolean;
  brokerCardsEnabled: boolean;
  premiumAdditionalAllowance: number;
  revision: number;
}

export interface PremiumAdminData extends PremiumConfiguration {
  metrics: Record<'freeUsers' | 'activeSubscribers' | 'expired' | 'cancelled' | 'pending' | 'revoked' | 'dayPassPurchases' | 'premiumRefunds', number>;
  revenue: { currency: string; amountMinor: number }[];
  subscriptions: {
    userId: string; fullName: string; product: string; state: string; startsAt?: string; expiresAt?: string;
    autoRenews: boolean; orderReference?: string; provider: string;
  }[];
  events: { state: string; expiresAt?: string; orderReference?: string; autoRenews: boolean; recordedAt: string }[];
  brokers: BrokerCard[];
  hasMore: boolean;
}

const metricLabels: Record<keyof PremiumAdminData['metrics'], string> = {
  freeUsers: 'Free users', activeSubscribers: 'Active subscribers', expired: 'Expired subscriptions',
  cancelled: 'Cancelled subscriptions', pending: 'Pending subscriptions', revoked: 'Revoked subscriptions',
  dayPassPurchases: 'Day Pass purchases', premiumRefunds: 'Verified Premium refunds',
};

const date = (value?: string | null) => value ? new Date(value).toLocaleString('en-IN', { timeZone: 'Asia/Kolkata' }) : '—';

export function PremiumManagement() {
  const [data, setData] = useState<PremiumAdminData>();
  const [config, setConfig] = useState<PremiumConfiguration>();
  const [query, setQuery] = useState('');
  const [search, setSearch] = useState('');
  const [state, setState] = useState('');
  const [page, setPage] = useState(1);
  const [revision, reload] = useState(0);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const [loadError, setLoadError] = useState('');
  useEffect(() => {
    const abort = new AbortController();
    const filters = new URLSearchParams({ page: String(page) });
    if (search) filters.set('q', search);
    if (state) filters.set('state', state);
    setLoadError('');
    void api.getPremiumAdmin(filters, abort.signal).then(result => {
      if (abort.signal.aborted) return;
      setData(result);
      setConfig({
        premiumEnabled: result.premiumEnabled, premiumCheckoutEnabled: result.premiumCheckoutEnabled, brokerCardsEnabled: result.brokerCardsEnabled,
        premiumAdditionalAllowance: result.premiumAdditionalAllowance, revision: result.revision,
      });
    }).catch(() => { if (!abort.signal.aborted) setLoadError('Could not load subscriptions. Refresh to retry.'); });
    return () => abort.abort();
  }, [page, revision, search, state]);

  const update = async (action: () => Promise<unknown>, success: string) => {
    setBusy(true);
    setNotice('');
    try { await action(); setNotice(success); reload(value => value + 1); }
    catch { setNotice('Could not save. Refresh the data before retrying.'); }
    finally { setBusy(false); }
  };

  return <section className="operations-view" aria-labelledby="premium-management-heading">
    <h2 id="premium-management-heading">Premium subscriptions and Broker Cards</h2>
    {loadError && <p role="alert">{loadError}</p>}
    {notice && <p role="status">{notice}</p>}
    <button className="btn btn-secondary btn-sm" type="button" onClick={() => reload(value => value + 1)}>Refresh</button>
    {data && <>
      <dl className="usage-metrics">{Object.entries(data.metrics).map(([key, value]) => <div key={key}>
        <dt>{metricLabels[key as keyof typeof metricLabels]}</dt><dd>{value}</dd>
      </div>)}</dl>
      <p>Verified Premium revenue {data.revenue.length
        ? data.revenue.map(total => new Intl.NumberFormat('en-IN', { style: 'currency', currency: total.currency })
          .format(total.amountMinor / 100)).join(', ')
        : '—'}</p>
      {config && <form className="operational-form" onSubmit={event => {
        event.preventDefault();
        void update(() => api.savePremiumConfiguration(config), 'Premium configuration saved.');
      }}>
        <h3>Plan configuration</h3>
        <label>Additional Premium searches per day <input className="text-input" required type="number" min={0} max={30}
          value={config.premiumAdditionalAllowance} onChange={event => setConfig({ ...config, premiumAdditionalAllowance: event.target.valueAsNumber })} /></label>
        <label><input type="checkbox" checked={config.premiumEnabled}
          onChange={event => setConfig({ ...config, premiumEnabled: event.target.checked })} /> Enable Premium benefits</label>
        <label><input type="checkbox" checked={config.premiumCheckoutEnabled}
          onChange={event => setConfig({ ...config, premiumCheckoutEnabled: event.target.checked })} /> Allow new Premium purchases when server-approved</label>
        <label><input type="checkbox" checked={config.brokerCardsEnabled}
          onChange={event => setConfig({ ...config, brokerCardsEnabled: event.target.checked })} /> Enable Broker Cards</label>
        <p>Set recurring prices and base plans in Google Play Console.</p>
        <button className="btn btn-primary" type="submit" disabled={busy}>Save Premium configuration</button>
      </form>}
      <form className="review-filters" onSubmit={event => { event.preventDefault(); setPage(1); setSearch(query.trim()); }}>
        <label>Search customers, orders or brokers <input className="text-input" type="search" maxLength={120} value={query} onChange={event => setQuery(event.target.value)} /></label>
        <label>Subscription status <select className="text-input" value={state} onChange={event => { setPage(1); setState(event.target.value); }}>
          <option value="">All statuses</option>
          {['Pending', 'Active', 'Grace', 'Hold', 'Paused', 'Cancelled', 'Expired', 'Revoked', 'Superseded'].map(option =>
            <option key={option}>{option}</option>)}
        </select></label>
        <button className="btn btn-primary" type="submit">Search</button>
      </form>
      <h3>Subscription records</h3>
      <div className="review-table" tabIndex={0} role="region" aria-label="Subscription records"><table className="enterprise-table">
        <thead><tr>{['Customer', 'Account ID', 'Product', 'Status', 'Activated', 'Expires', 'Provider', 'Store order', 'Renews'].map(label => <th key={label} scope="col">{label}</th>)}</tr></thead>
        <tbody>{data.subscriptions.map((row, index) => <tr key={`${row.userId}-${index}`}>
          <td>{row.fullName}</td><td>{row.userId}</td><td>{row.product}</td><td>{row.state}</td>
          <td>{date(row.startsAt)}</td><td>{date(row.expiresAt)}</td><td>{row.provider}</td>
          <td>{row.orderReference ?? '—'}</td><td>{row.autoRenews ? 'Yes' : 'No'}</td>
        </tr>)}</tbody>
      </table></div>
      {!data.subscriptions.length && <p>No matching subscriptions.</p>}
      <h3>Lifecycle and renewal activity</h3>
      <ul>{data.events.map((event, index) => <li key={`${event.recordedAt}-${index}`}>
        {date(event.recordedAt)} · {event.state} · {event.orderReference ?? 'No store order'} · expiry {date(event.expiresAt)}
      </li>)}</ul>
      <h3>Broker profiles</h3>
      {data.brokers.map(card => <article key={card.brokerId}>
        <h4>{card.brokerName}</h4>
        <p>{card.brokerId} · {card.businessName} · {card.operatingLocation}</p>
        <p>{[card.businessDescription, card.publicPhone, card.suspended ? 'Suspended' : card.active ? 'Active' : 'Inactive'].filter(Boolean).join(' · ')}</p>
        {card.publicUrl && <a href={card.publicUrl} target="_blank" rel="noreferrer">Open public profile</a>}
        <button className="btn btn-secondary btn-sm" type="button" disabled={busy} onClick={() => void update(
          () => api.moderateBroker(card.brokerId, !card.suspended), card.suspended ? 'Profile restored.' : 'Profile suspended.',
        )}>{card.suspended ? 'Restore profile' : 'Suspend profile'}</button>
      </article>)}
      {!data.brokers.length && <p>No matching broker profiles.</p>}
      <button className="btn btn-secondary btn-sm" type="button" disabled={page === 1} onClick={() => setPage(value => value - 1)}>Previous page</button>
      <span> Page {page} </span>
      <button className="btn btn-secondary btn-sm" type="button" disabled={!data.hasMore} onClick={() => setPage(value => value + 1)}>Next page</button>
    </>}
  </section>;
}
