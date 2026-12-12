import { useEffect, useState } from 'react';
import type { DayPassTransaction } from '@greenart/shared-types';
import { api } from '../services/api';
import './operationalForms.css';

export interface UsageSettings {
  freeAllowance: number;
  paidAllowance: number;
  dailyPaidCap: number;
  enabled: boolean;
  androidProduct?: string;
  iosProduct?: string;
  revision: number;
}

const metrics = [
  ['requests', 'Valuation requests today'], ['freeConsumed', 'Free checks consumed'], ['paidConsumed', 'Paid checks consumed'],
  ['usersAtLimit', 'Users who reached the daily limit'], ['purchases', 'Purchase records today'],
  ['activePremiumUsers', 'Active Day Pass users'], ['expiredPasses', 'Expired day passes'],
  ['successfulPayments', 'Verified payments today'], ['failedPayments', 'Failed or revoked today'], ['refunds', 'Refunded today'],
] as const;

export interface UsageMonetizationData {
  settings: UsageSettings;
  metrics: Record<typeof metrics[number][0], number> & { grossVerified: { currency: string; amountMinor: number }[] };
  items: { payment: DayPassTransaction; fullName: string; email: string }[];
  audit: { id: string; actorId: string; action: string; detail: string; createdAt: string }[];
  resetAt: string;
  checkoutApproved: boolean;
  hasMore: boolean;
}

function money(amount: number, currency: string) {
  return new Intl.NumberFormat('en-IN', { style: 'currency', currency }).format(amount / 100);
}

function dateTime(timestamp: string) {
  return new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Kolkata' }).format(new Date(timestamp));
}

export function UsageMonetizationView() {
  const [data, setData] = useState<UsageMonetizationData>();
  const [fields, setFields] = useState<UsageSettings>();
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('');
  const [page, setPage] = useState(1);
  const [reload, setReload] = useState(0);
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState('');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setLoadError('');
    const timer = window.setTimeout(() => {
      const filters = new URLSearchParams({ q: query.trim(), state: status, page: String(page) });
      void api.getUsageMonetization(filters, controller.signal).then(next => {
        if (controller.signal.aborted) return;
        setData(next);
        setFields(previous => previous ?? next.settings);
      }).catch(() => {
        if (!controller.signal.aborted) setLoadError('Usage data could not be loaded. Check the backend and migration, then retry.');
      }).finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    }, 220);
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [page, query, reload, status]);

  const change = <K extends keyof UsageSettings>(key: K, value: UsageSettings[K]) => {
    setFields(previous => previous ? { ...previous, [key]: value } : previous);
    setNotice('');
  };

  const save = async () => {
    if (!fields || busy) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      const saved = await api.saveUsageMonetization({
        ...fields, androidProduct: fields.androidProduct?.trim() || undefined, iosProduct: fields.iosProduct?.trim() || undefined,
      });
      setFields(saved);
      setNotice('Usage settings saved.');
      setReload(value => value + 1);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Settings could not be saved.');
    } finally {
      setBusy(false);
    }
  };

  return <section className="operations-view" aria-labelledby="monetization-heading">
    <header className="workspace-heading">
      <h1 id="monetization-heading">Usage &amp; Monetization</h1>
      <p className="workspace-description">Daily price checks, day passes, and verified store transactions.</p>
    </header>
    {loadError && <div className="flash-banner flash-error" role="alert">{loadError}
      <button className="btn btn-secondary btn-sm" type="button" onClick={() => { setFields(undefined); setReload(value => value + 1); }}>Reload</button>
    </div>}
    {loading && <p role="status">Loading usage data…</p>}
    {data && <>
      <p className="workspace-description">Next reset {dateTime(data.resetAt)} IST · Checkout {data.checkoutApproved ? 'enabled' : 'disabled'}</p>
      <dl className="usage-metrics">
        {metrics.map(([key, label]) => <div key={key}><dt>{label}</dt><dd>{data.metrics[key].toLocaleString('en-IN')}</dd></div>)}
        <div><dt>Gross verified revenue today</dt><dd>{data.metrics.grossVerified.length
          ? data.metrics.grossVerified.map(item => money(item.amountMinor, item.currency)).join(' · ') : 'No verified revenue'}</dd></div>
      </dl>
      {fields && <form className="operational-form" onSubmit={event => { event.preventDefault(); void save(); }}>
        <fieldset className="operational-fields" disabled={busy}>
          <legend>Usage settings</legend>
          <label>Daily free checks<input className="text-input" type="number" required min={0} max={30} value={fields.freeAllowance}
            onChange={event => change('freeAllowance', event.target.valueAsNumber)} /></label>
          <label>Checks per paid pass<input className="text-input" type="number" required min={0} max={100} value={fields.paidAllowance}
            onChange={event => change('paidAllowance', event.target.valueAsNumber)} /></label>
          <label>Daily paid check cap<input className="text-input" type="number" required min={0} max={100} value={fields.dailyPaidCap}
            onChange={event => change('dailyPaidCap', event.target.valueAsNumber)} /></label>
          <label>Play Store product ID<input className="text-input" maxLength={120} value={fields.androidProduct ?? ''}
            onChange={event => change('androidProduct', event.target.value)} /></label>
          <label>App Store product ID<input className="text-input" maxLength={120} value={fields.iosProduct ?? ''}
            onChange={event => change('iosProduct', event.target.value)} /></label>
          <label className="operational-checkbox"><input type="checkbox" checked={fields.enabled}
            onChange={event => change('enabled', event.target.checked)} />Enable paid checkout</label>
        </fieldset>
        <p className="workspace-description">The Play Store and App Store determine checkout prices. Enabling purchases requires owner-approved server setup.</p>
        {error && <p className="flash-error" role="alert">{error}</p>}
        {notice && <p role="status">{notice}</p>}
        <button className="btn btn-primary" disabled={busy}>{busy ? 'Saving…' : 'Save usage settings'}</button>
      </form>}
      <section className="review-section" aria-labelledby="purchase-history">
        <h2 id="purchase-history">Payment history</h2>
        <div className="review-filters">
          <label>Search user or reference<input className="text-input" type="search" maxLength={120} value={query}
            onChange={event => { setQuery(event.target.value); setPage(1); }} /></label>
          <label>Payment status<select className="text-input" value={status} onChange={event => { setStatus(event.target.value); setPage(1); }}>
            <option value="">All statuses</option>
            {['Pending', 'Verified', 'Failed', 'Refunded', 'Revoked'].map(value => <option key={value}>{value}</option>)}
          </select></label>
        </div>
        {!loading && !loadError && (data.items.length === 0 ? <p>No payments match these filters.</p> : <div className="review-table" tabIndex={0} role="region" aria-label="Valuation payments">
          <table className="enterprise-table">
            <thead><tr><th>User</th><th>Reference</th><th>Payment</th><th>Amount</th><th>Purchase time IST</th><th>Pass expiration IST</th></tr></thead>
            <tbody>{data.items.map(({ payment, fullName, email }) => <tr key={payment.id}>
              <td>{fullName}<div>{email}</div></td><td>{payment.reference}</td><td>{payment.state}</td>
              <td>{payment.amountMinor == null || !payment.currency ? '—' : money(payment.amountMinor, payment.currency)}</td>
              <td>{dateTime(payment.purchasedAt)}</td>
              <td>{payment.state === 'Verified' ? `${dateTime(payment.expiresAt)} · ${payment.allowance} checks` : '—'}</td>
            </tr>)}</tbody>
          </table>
        </div>)}
        <nav className="operation-actions" aria-label="Payment pages">
          <button className="btn btn-secondary btn-sm" disabled={loading || page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button>
          <span>Page {page}</span>
          <button className="btn btn-secondary btn-sm" disabled={loading || !data.hasMore} onClick={() => setPage(value => value + 1)}>Next</button>
        </nav>
      </section>
      {!!data.audit.length && <section className="review-section"><h2>Recent usage changes</h2><ul>
        {data.audit.map(item => <li key={item.id}>{dateTime(item.createdAt)} IST · {item.detail}</li>)}
      </ul></section>}
    </>}
  </section>;
}
