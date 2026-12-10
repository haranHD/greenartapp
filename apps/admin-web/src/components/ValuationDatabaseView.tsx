import { useEffect, useRef, useState } from 'react';
import { api, ValuationDatabasePage, ValuationMarketPage, ValuationMarketRow } from '../services/api';
import './valuationDatabase.css';

const emptyFilters = { q: '', district: '', category: '' };
const currency = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 });
const date = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeZone: 'Asia/Kolkata' });
const price = (value?: number) => value == null ? '—' : currency.format(value);
const change = (value?: number) => value == null ? '—' : `${value > 0 ? '+' : ''}${value}%`;
const categories: Record<string, string> = {
  Residential: 'Residential',
  Commercial: 'Commercial',
  AgriculturalDry: 'Dry agricultural land',
  AgriculturalWet: 'Wet agricultural land',
  Industrial: 'Industrial',
};
const evidenceTypes: Record<string, string> = {
  AdvertisedAskingPrice: 'Advertised asking prices',
  VerifiedTransaction: 'Verified transactions',
  MixedVerifiedAndAsking: 'Transactions and asking prices',
  ClaudeIndicativeEstimate: 'Indicative Claude estimate',
};
const evidenceScopes: Record<string, string> = {
  LocalitySpecific: 'Same locality',
  NearbyMarket: 'Nearby market',
  BroaderMarket: 'Broader market',
};
const label = (value?: string, labels: Record<string, string> = {}) =>
  value ? labels[value] ?? value.replace(/([a-z0-9])([A-Z])/g, '$1 $2') : '—';
const formatDate = (value: string) => date.format(new Date(value));
const evidenceLabel = (row: ValuationMarketRow) =>
  [row.evidenceType && label(row.evidenceType, evidenceTypes), row.evidenceScope && label(row.evidenceScope, evidenceScopes)]
    .filter(Boolean).join(' · ') || '—';


export const ValuationDatabaseView = () => {
  const [filters, setFilters] = useState(emptyFilters);
  const [submitted, setSubmitted] = useState(emptyFilters);
  const [page, setPage] = useState(1);
  const [data, setData] = useState<ValuationDatabasePage | null>(null);
  const [selected, setSelected] = useState<ValuationMarketRow | null>(null);
  const [historyPage, setHistoryPage] = useState(1);
  const [history, setHistory] = useState<ValuationMarketPage | null>(null);
  const [error, setError] = useState('');
  const [historyError, setHistoryError] = useState('');
  const historyHeading = useRef<HTMLHeadingElement | null>(null);
  const historyTrigger = useRef<HTMLButtonElement | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    setData(null);
    setError('');
    void api.getValuations(submitted, page, controller.signal)
      .then(value => { if (!controller.signal.aborted) setData(value); })
      .catch(() => { if (!controller.signal.aborted) setError('The valuation database could not be loaded.'); });
    return () => controller.abort();
  }, [submitted, page]);

  useEffect(() => {
    if (!selected) return;
    const controller = new AbortController();
    setHistory(null);
    setHistoryError('');
    void api.getValuationHistory(selected.locationKey, selected.category, historyPage, controller.signal)
      .then(value => { if (!controller.signal.aborted) setHistory(value); })
      .catch(() => { if (!controller.signal.aborted) setHistoryError('Valuation history could not be loaded.'); });
    return () => controller.abort();
  }, [selected, historyPage]);

  useEffect(() => {
    if (selected) historyHeading.current?.focus();
  }, [selected]);

  const closeHistory = () => {
    setSelected(null);
    historyTrigger.current?.focus();
  };

  const info = data?.summary;
  return (
    <div className="panel-card valuation-database">
      <div className="panel-card-header">
        <div>
          <h3>Valuation Database</h3>
          <p className="panel-card-subtitle">AI-assisted market estimates and their underlying evidence types.</p>
        </div>
      </div>
      <div className="panel-card-body">
        {info && <dl className="valuation-summary">
          {[
            ['Researched locations', info.locations], ['Current category prices', info.currentRecords],
            ['Historical category prices', info.historicalRecords], ['Total snapshots', info.snapshots],
            ['Due for refresh', info.due], ['Cache hits', info.cacheHits],
            ['Refreshes this month', `${info.successfulRefreshes} succeeded, ${info.failedRefreshes} failed`],
            ['AI workflows this month', info.aiCalls], ['Tavily calls this month', info.tavilyCalls],
            ['Reported AI tokens this month', info.inputTokens + info.outputTokens],
            ['Estimated cost this month', `$ ${info.estimatedCostUsd.toFixed(2)}`],
            ['Estimated refresh budget remaining', `$ ${data.remainingEstimatedRefreshUsd.toFixed(2)}`],
            ['Last research', info.lastResearchUtc ? date.format(new Date(info.lastResearchUtc)) : '—'],
          ].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}
        </dl>}
        <form className="valuation-filters"
          onSubmit={event => { event.preventDefault(); setPage(1); setSelected(null); setSubmitted({ ...filters }); }}>
          <label>Location<input maxLength={100} value={filters.q} onChange={event => setFilters({ ...filters, q: event.target.value })} /></label>
          <label>District<input maxLength={100} value={filters.district} onChange={event => setFilters({ ...filters, district: event.target.value })} /></label>
          <label>Land category<select value={filters.category} onChange={event => setFilters({ ...filters, category: event.target.value })}>
            <option value="">All categories</option>
            {Object.entries(categories).map(([value, text]) => <option key={value} value={value}>{text}</option>)}
          </select></label>
          <button type="submit" className="btn btn-primary">Search</button>
        </form>
        {error ? <p role="alert">{error}</p> : !data ? <p role="status">Loading valuations…</p> :
          data.items.length === 0 ? <p>No saved valuations match these filters.</p> :
          <ul className="valuation-records" role="list" aria-label="Current valuations">
            {data.items.map(row => (
              <li className="valuation-record valuation-current-record" key={`${row.locationKey}:${row.category}`}>
                <div className="valuation-record-title">
                  <strong>{[row.locality, row.district].filter(Boolean).join(', ') || 'Selected location'}</strong>
                  <span>{label(row.category, categories)}</span>
                </div>
                <dl className="valuation-record-group">
                  <div><dt>Price per cent</dt><dd className="valuation-price">{price(row.centralPerCent)}</dd></div>
                  <div><dt>Research date</dt><dd>{row.researchDate ?? '—'}</dd></div>
                </dl>
                <dl className="valuation-record-group valuation-trends" aria-label="Price changes">
                  <div><dt>1 month</dt><dd>{change(row.monthlyChangePercent)}</dd></div>
                  <div><dt>1 year</dt><dd>{change(row.yearlyChangePercent)}</dd></div>
                </dl>
                <dl className="valuation-record-group">
                  <div><dt>Evidence</dt><dd>{evidenceLabel(row)}</dd></div>
                  <div><dt>Confidence</dt><dd>{row.confidence ?? '—'}</dd></div>
                  <div><dt>Comparables</dt><dd>{row.comparableCount ?? '—'}</dd></div>
                </dl>
                <div className="valuation-record-actions">
                  <dl className="valuation-record-group">
                    <div><dt>Freshness</dt><dd title={formatDate(row.expiresUtc)}>{Date.parse(row.expiresUtc) > Date.now() ? 'Fresh' : 'Expired'}</dd></div>
                    <div><dt>Next refresh</dt><dd>{formatDate(row.nextRefreshUtc)}</dd></div>
                    {row.refreshStatus && <div><dt>Refresh status</dt><dd>{label(row.refreshStatus)}</dd></div>}
                  </dl>
                  <button type="button" className="btn" aria-expanded={selected?.valuationId === row.valuationId && selected?.category === row.category}
                    onClick={event => {
                      historyTrigger.current = event.currentTarget;
                      setHistoryPage(1);
                      setSelected(row);
                    }}>View history</button>
                </div>
              </li>
            ))}
          </ul>
        }
        {data && <Pagination page={page} hasMore={data.hasMore} setPage={setPage} />}
        {selected && (
          <section className="valuation-history" aria-labelledby="valuation-history-title">
            <div className="valuation-history-heading">
              <h4 ref={historyHeading} id="valuation-history-title" tabIndex={-1}>{selected.locality ?? 'Selected location'} · {label(selected.category, categories)} history</h4>
              <button type="button" className="btn" onClick={closeHistory}>Close history</button>
            </div>
            {historyError ? <p role="alert">{historyError}</p> : !history ? <p role="status">Loading history…</p> :
              history.items.length === 0 ? <p>No historical prices on this page.</p> :
                <ol className="valuation-records" role="list" aria-label="Historical valuations">
                  {history.items.map(row => (
                    <li className="valuation-record valuation-history-record" key={row.valuationId}>
                      <dl className="valuation-record-group">
                        <div><dt>Research date</dt><dd>{row.researchDate ?? '—'}</dd></div>
                        <div><dt>Saved</dt><dd>{formatDate(row.createdUtc)}</dd></div>
                      </dl>
                      <dl className="valuation-record-group" aria-label="Prices per cent">
                        <div><dt>Low / cent</dt><dd>{price(row.lowPerCent)}</dd></div>
                        <div><dt>Central / cent</dt><dd className="valuation-price">{price(row.centralPerCent)}</dd></div>
                        <div><dt>High / cent</dt><dd>{price(row.highPerCent)}</dd></div>
                      </dl>
                      <dl className="valuation-record-group">
                        <div><dt>Evidence</dt><dd>{evidenceLabel(row)}</dd></div>
                        <div><dt>Confidence</dt><dd>{row.confidence ?? '—'}</dd></div>
                        <div><dt>Comparables</dt><dd>{row.comparableCount ?? '—'}</dd></div>
                      </dl>
                      <dl className="valuation-record-group">
                        <div><dt>Provider</dt><dd>{[label(row.provider, { ClaudeNative: 'Claude · native search' }), row.model].filter(Boolean).join(' · ')}</dd></div>
                        <div><dt>Attribution</dt><dd>{(JSON.parse(row.attribution) as string[]).filter(Boolean).join(' · ') || '—'}</dd></div>
                      </dl>
                    </li>
                  ))}
                </ol>
            }
            {history && <Pagination page={historyPage} hasMore={history.hasMore} setPage={setHistoryPage} />}
          </section>
        )}
      </div>
    </div>
  );
};

const Pagination = ({ page, hasMore, setPage }: { page: number; hasMore: boolean; setPage: (page: number) => void }) =>
  <div className="valuation-pagination">
    <button type="button" className="btn" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
    <span>Page {page}</span>
    <button type="button" className="btn" disabled={!hasMore} onClick={() => setPage(page + 1)}>Next</button>
  </div>;
