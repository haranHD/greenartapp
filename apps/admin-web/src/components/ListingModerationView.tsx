import { GpsReview } from "./GpsReview";
import { useEffect, useRef, useState } from 'react';
import { ListingStatus, listingStatusLabel, normalizeListingSaleStatus, normalizeListingStatus } from '@greenart/shared-types';
import { api, type AdminPropertyReview, type PropertyDecision, type PropertyReviewMedia } from '../services/api';
import './operationalForms.css';

const money = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 });
const filters = [
  ['PendingReview', 'Pending review'], ['Active', 'Approved'], ['NeedsChanges', 'Changes requested'],
  ['Rejected', 'Rejected'], ['Suspended', 'Suspended'], ['Draft', 'Draft'], ['Sold', 'Sold'], ['Archived', 'Archived'],
];
const decisions: Record<PropertyDecision, string> = {
  Active: 'Approve & publish', NeedsChanges: 'Request corrections', Rejected: 'Reject submission', Suspended: 'Suspend publication',
};
const categories = ['Residential', 'Commercial', 'Dry agricultural', 'Wet agricultural', 'Industrial'];

function statusOf(row: AdminPropertyReview) {
  return listingStatusLabel(normalizeListingStatus(row.listing.status), normalizeListingSaleStatus(row.listing.saleStatus));
}

function PropertyAttachments({ media }: { media: PropertyReviewMedia[] }) {
  const [busy, setBusy] = useState<string | null>(null);
  const [preview, setPreview] = useState<{ url: string; label: string } | null>(null);
  const [error, setError] = useState('');
  const mounted = useRef(false);
  const previewUrl = useRef<string | null>(null);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
      if (previewUrl.current) URL.revokeObjectURL(previewUrl.current);
    };
  }, []);

  async function open(file: PropertyReviewMedia, label: string, download: boolean) {
    setBusy(file.id);
    setError('');
    try {
      const url = await api.fetchAuthorizedMediaObjectUrl(file.url);
      if (!mounted.current) { URL.revokeObjectURL(url); return; }
      if (download) {
        const extensions: Record<string, string> = { 'application/pdf': 'pdf', 'image/jpeg': 'jpg', 'image/png': 'png', 'image/webp': 'webp' };
        const link = document.createElement('a');
        link.href = url;
        link.download = `property-${file.id}.${extensions[file.contentType] ?? 'bin'}`;
        link.click();
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      } else {
        if (previewUrl.current) URL.revokeObjectURL(previewUrl.current);
        previewUrl.current = url;
        setPreview({ url, label });
      }
    } catch (cause) {
      if (mounted.current) setError(cause instanceof Error ? cause.message : 'Could not open the attachment.');
    } finally {
      if (mounted.current) setBusy(null);
    }
  }

  const photos = media.filter(item => item.kind === 0 || item.kind === 'Photo');
  const documents = media.filter(item => item.kind === 1 || item.kind === 'VerificationDocument');
  return (
    <section className="review-section">
      <h4>Property photos</h4>
      {photos.length === 0 && <p>No photos attached.</p>}
      <div className="operation-actions">
        {photos.map((photo, index) => <button className="btn btn-secondary btn-sm" type="button" key={photo.id}
          disabled={busy !== null} onClick={() => void open(photo, `Property photo ${index + 1}`, false)}>
          {busy === photo.id ? 'Opening…' : `View photo ${index + 1}`}
        </button>)}
      </div>
      {preview && <img className="review-preview" src={preview.url} alt={preview.label} />}
      <h4>Private documents</h4>
      <p>These files support the submission review. Review does not establish legal ownership or clear title.</p>
      {documents.length === 0 && <p>No private verification documents attached.</p>}
      <div className="operation-actions">
        {documents.map((document, index) => <button className="btn btn-secondary btn-sm" type="button" key={document.id}
          disabled={busy !== null} onClick={() => void open(document, '', true)}>
          {busy === document.id ? 'Opening…' : `Download document ${index + 1}`}
        </button>)}
      </div>
      {error && <p role="alert" className="flash-error">{error}</p>}
    </section>
  );
}

export function ListingModerationView({ refreshKey, onReviewed }: { refreshKey: number; onReviewed: () => void }) {
  const [rows, setRows] = useState<AdminPropertyReview[]>([]);
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('PendingReview');
  const [saleStatus, setSaleStatus] = useState('');
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [reload, setReload] = useState(0);
  const [detailReload, setDetailReload] = useState(0);
  const [selected, setSelected] = useState<string | null>(null);
  const [detail, setDetail] = useState<AdminPropertyReview | null>(null);
  const [detailError, setDetailError] = useState('');
  const [decision, setDecision] = useState<PropertyDecision | ''>('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const dialog = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError('');
    const timer = window.setTimeout(() => {
      const params = new URLSearchParams({ page: String(page), pageSize: '20' });
      if (search.trim()) params.set('q', search.trim());
      if (status) params.set('status', status);
      if (saleStatus) params.set('saleStatus', saleStatus);
      void api.getAdminProperties(params, controller.signal).then(result => {
        if (controller.signal.aborted) return;
        if (page > 1 && result.items.length === 0) { setPage(value => value - 1); return; }
        setRows(result.items);
        setHasMore(result.hasMore);
      }).catch(cause => {
        if (!controller.signal.aborted) setError(cause instanceof Error ? cause.message : 'Could not load property submissions.');
      }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    }, 200);
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [page, status, saleStatus, search, refreshKey, reload]);

  useEffect(() => {
    if (!selected) return;
    const controller = new AbortController();
    setDetail(null);
    setDetailError('');
    void api.getAdminProperty(selected, controller.signal)
      .then(result => { if (!controller.signal.aborted) setDetail(result); })
      .catch(cause => { if (!controller.signal.aborted) setDetailError(cause instanceof Error ? cause.message : 'Could not load property details.'); });
    return () => controller.abort();
  }, [selected, detailReload]);

  function open(id: string) {
    setDetail(null);
    setDetailError('');
    setNotice('');
    setDecision('');
    setReason('');
    setSelected(id);
    dialog.current?.showModal();
  }

  async function moderate() {
    if (!detail || !decision) return;
    setBusy(true);
    setDetailError('');
    setNotice('');
    try {
      const updated = await api.moderateProperty(detail.listing.id, decision, detail.listing.version, reason.trim() || undefined);
      setDetail(updated);
      setDecision('');
      setReason('');
      setNotice('Decision saved.');
      onReviewed();
    } catch (cause) {
      setDetailError(cause instanceof Error ? cause.message : 'Could not save the decision.');
    } finally {
      setBusy(false);
    }
  }

  const listing = detail?.listing;
  const current = listing && normalizeListingStatus(listing.status);
  const allowed: PropertyDecision[] = current === ListingStatus.PendingReview ? ['Active', 'NeedsChanges', 'Rejected']
    : current === ListingStatus.Active ? ['Suspended'] : current === ListingStatus.Suspended ? ['NeedsChanges'] : [];

  return (
    <section className="operations-view" aria-labelledby="property-review-title">
      <div className="workspace-intro">
        <h1 id="property-review-title">Listing Moderation</h1>
        <p className="workspace-description">Review seller submissions and manage marketplace publication.</p>
      </div>
      <div className="review-filters">
        <label>Search properties<input className="text-input" type="search" value={search} maxLength={120}
          placeholder="Title, seller, locality or survey number" onChange={event => { setSearch(event.target.value); setPage(1); }} /></label>
        <label>Review status<select className="text-input" value={status} onChange={event => { setStatus(event.target.value); if (event.target.value !== 'Active') setSaleStatus(''); setPage(1); }}>
          <option value="">All statuses</option>{filters.map(([value,label]) => <option key={value} value={value}>{label}</option>)}
        </select></label>
        <label>Publication<select className="text-input" value={saleStatus}
          onChange={event => { setSaleStatus(event.target.value); setStatus(event.target.value ? 'Active' : ''); setPage(1); }}>
          <option value="">All publication states</option><option value="Available">Published</option><option value="Unpublished">Unpublished</option>
        </select></label>
      </div>
      {loading && <p role="status">Loading property submissions…</p>}
      {error && <div className="flash-banner flash-error" role="alert"><span>{error}</span>
        <button className="btn btn-sm" type="button" onClick={() => setReload(value => value + 1)}>Retry</button></div>}
      {!loading && !error && (rows.length ? (
        <>
          <div className="review-table" role="region" aria-label="Property submissions" tabIndex={0}>
            <table className="enterprise-table">
              <thead><tr><th>Property</th><th>Seller</th><th>Asking price</th><th>Status</th><th>Action</th></tr></thead>
              <tbody>{rows.map(row => <tr key={row.listing.id}>
                <td><strong>{row.listing.title}</strong><div>{row.listing.locality}, {row.listing.district}</div></td>
                <td>{row.sellerName}</td><td>{money.format(row.listing.askingPriceTotal)}</td><td>{statusOf(row)}</td>
                <td><button type="button" className="btn btn-secondary btn-sm" onClick={() => open(row.listing.id)}>View submission</button></td>
              </tr>)}</tbody>
            </table>
          </div>
          <nav className="operation-actions" aria-label="Property pages">
            <button className="btn btn-secondary btn-sm" disabled={page === 1} onClick={() => setPage(value => value - 1)}>Previous</button>
            <span>Page {page}</span>
            <button className="btn btn-secondary btn-sm" disabled={!hasMore} onClick={() => setPage(value => value + 1)}>Next</button>
          </nav>
        </>
      ) : <p>No properties match the selected filters.</p>)}

      <dialog ref={dialog} className="operational-dialog review-dialog" aria-labelledby="property-dossier-title"
        onClose={() => setSelected(null)} onCancel={event => { if (busy) event.preventDefault(); }}>
        <div className="review-dialog-header">
          <h2 id="property-dossier-title">{listing?.title ?? 'Property submission'}</h2>
          <button type="button" className="btn btn-secondary btn-sm" disabled={busy} onClick={() => dialog.current?.close()}>Close</button>
        </div>
        {!detail && !detailError && <p role="status">Loading property details…</p>}
        {detailError && <div className="flash-banner flash-error" role="alert"><span>{detailError}</span>
          <button type="button" className="btn btn-sm" disabled={busy} onClick={() => { setDecision(''); setReason(''); setDetailReload(value => value + 1); }}>Reload submission</button>
        </div>}
        {notice && <p role="status">{notice}</p>}
        {detail && listing && (
          <>
            <dl className="review-details">
              <div><dt>Status</dt><dd>{statusOf(detail)}</dd></div>
              <div><dt>Seller</dt><dd>{detail.sellerName}<br />{detail.sellerEmail}{detail.sellerPhone && <><br />{detail.sellerPhone}</>}</dd></div>
              <div><dt>Location</dt><dd>{[listing.streetAddress, listing.landmark, listing.locality, listing.village, listing.taluk, listing.district, listing.state].filter(Boolean).join(', ')}<br />{listing.latitude}, {listing.longitude}</dd></div>
              <div><dt>Land details</dt><dd>{categories[Number(listing.landUsage)] ?? listing.landUsage} · {listing.extentCent} cents · {listing.extentSqFt} sq ft
                {listing.surveyNumber && <><br />Survey number {listing.surveyNumber}</>}
                {listing.landClassification && <><br />{listing.landClassification}</>}</dd></div>
              <div><dt>Asking price</dt><dd>{money.format(listing.askingPriceTotal)} · {money.format(listing.askingRatePerCent)} per cent{listing.negotiable ? ' · Negotiable' : ''}{listing.pricingNotes && <><br />{listing.pricingNotes}</>}</dd></div>
              <div><dt>Access and amenities</dt><dd>{[listing.roadAccess, listing.roadWidthFeet ? `Road width ${listing.roadWidthFeet} ft` : '', listing.roadFrontageFeet ? `Frontage ${listing.roadFrontageFeet} ft` : '', listing.waterAvailable ? 'Water' : '', listing.electricityAvailable ? 'Electricity' : '', listing.fenced ? 'Fenced' : '', listing.plotDimensions, listing.approvalDetails].filter(Boolean).join(' · ') || 'None recorded'}</dd></div>
            </dl>
            {listing.description && <p className="review-description">{listing.description}</p>}
            <PropertyAttachments key={`${listing.id}:${listing.version}`} media={listing.media} />
            <GpsReview key={listing.id + listing.version} listing={listing} />
            {!!detail.moderationHistory.length && <section className="review-section"><h4>Review history</h4><ul>
              {detail.moderationHistory.map(entry => <li key={entry.listingVersion}>
                <strong>{listingStatusLabel(normalizeListingStatus(entry.newStatus))}</strong> · {new Date(entry.createdAtUtc).toLocaleString()}
                {entry.reason && <div>{entry.reason}</div>}
                {entry.notes && <div>{entry.notes}</div>}
              </li>)}
            </ul></section>}
            {allowed.length > 0 && <form className="operational-dialog review-decision"
              onSubmit={event => { event.preventDefault(); void moderate(); }}>
              <label>Decision<select className="text-input" required value={decision} disabled={busy}
                onChange={event => { setDecision(event.target.value as PropertyDecision | ''); setReason(''); }}>
                <option value="">Choose a decision</option>
                {allowed.map(action => <option key={action} value={action}>{decisions[action]}</option>)}
              </select></label>
              {decision && <label>{decision === 'Active' ? 'Decision note (optional)' : 'Reason visible to the seller'}
                <textarea className="text-input" rows={3} maxLength={1000} required={decision !== 'Active'}
                  disabled={busy} value={reason} onChange={event => setReason(event.target.value)} />
              </label>}
              <button className="btn btn-primary" type="submit" disabled={busy || !decision}>{busy ? 'Saving…' : decision ? decisions[decision] : 'Save decision'}</button>
            </form>}
          </>
        )}
      </dialog>
    </section>
  );
}
