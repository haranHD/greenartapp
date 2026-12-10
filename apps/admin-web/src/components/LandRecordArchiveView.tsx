import { useEffect, useState } from 'react';
import { api, ArchivedLandRecord } from '../services/api';

const rate = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 2 });

export function LandRecordArchiveView({ search, refreshKey }: { search: string; refreshKey: number }) {
  const [rows, setRows] = useState<ArchivedLandRecord[]>([]);
  const [selection, setSelection] = useState({ query: '', page: 1 });
  const [hasMore, setHasMore] = useState(false);
  const [loading, setLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState('');
  const [reload, setReload] = useState(0);
  const query = search.trim().slice(0, 150);
  const page = selection.query === query ? selection.page : 1;

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setErrorMessage('');
    const timer = window.setTimeout(() => {
      api.getArchivedLandRecords(query, page, controller.signal)
        .then(result => {
          if (controller.signal.aborted) return;
          setRows(result.items);
          setHasMore(result.hasMore);
        })
        .catch(error => { if (!controller.signal.aborted) setErrorMessage(error.message); })
        .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    }, 200);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [query, page, reload, refreshKey]);

  return (
    <section className="operations-view" aria-labelledby="land-archive-heading">
      <div className="workspace-intro">
        <h1 id="land-archive-heading">Land Records</h1>
        <p className="workspace-description">Browse the archived land price records and their recorded sources.</p>
      </div>
      {loading && <p role="status">Loading land records…</p>}
      {errorMessage && <div className="flash-banner flash-error" role="alert"><span>{errorMessage}</span><button className="btn btn-sm" onClick={() => setReload(value => value + 1)}>Retry</button></div>}
      {!loading && !errorMessage && (
        <>
          {rows.length === 0 ? <p>No matching land records.</p> : (
            <div role="region" aria-label="Land records" tabIndex={0} style={{ overflowX: 'auto' }}>
              <table className="enterprise-table" style={{ minWidth: 740 }}>
                <thead><tr><th>Location</th><th>Land use</th><th>Rate per cent</th><th>Source</th><th>Status</th><th>Observed</th></tr></thead>
                <tbody>{rows.map(row => (
                  <tr key={row.id}>
                    <td><strong>{row.locality}</strong><div>{row.district}</div></td>
                    <td>{row.landUsage}</td>
                    <td>{rate.format(row.ratePerCent)}</td>
                    <td>{row.sourceCategory}{row.isSynthetic && <div>Synthetic record</div>}</td>
                    <td>{row.verificationStatus}</td>
                    <td>{new Date(row.observationDate).toLocaleDateString()}</td>
                  </tr>
                ))}</tbody>
              </table>
            </div>
          )}
          {(page > 1 || hasMore) && (
            <div className="dashboard-actions">
              <button className="btn btn-sm" disabled={page <= 1} onClick={() => setSelection({ query, page: page - 1 })}>Previous</button>
              <span>Page {page}</span>
              <button className="btn btn-sm" disabled={!hasMore} onClick={() => setSelection({ query, page: page + 1 })}>Next</button>
            </div>
          )}
        </>
      )}
    </section>
  );
}
