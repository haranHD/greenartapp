import { useEffect, useState } from 'react';
import { api, type Evidence, type ReviewStatus } from '../services/api';
import { GoogleMapsExplorer } from './GoogleMapsExplorer';

type Listing = { id: string; latitude: number; longitude: number };
const actions: Record<ReviewStatus, string> = {
  Accepted: 'Accept Evidence', Replacement: 'Request Replacement', Flagged: 'Flag for Review', Rejected: 'Reject Evidence',
};

function Photo({ path, title }: { path: string; title: string }) {
  const [src, setSrc] = useState('');
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let live = true;
    let blob = '';
    api.fetchAuthorizedMediaObjectUrl(path).then(url => {
      if (!live) return URL.revokeObjectURL(url);
      blob = url;
      setSrc(url);
    }).catch(() => setFailed(true));
    return () => { live = false; if (blob) URL.revokeObjectURL(blob); };
  }, [path]);
  return <div>{title}{failed ? ' unavailable' : src && <a href={src} download={title + '.jpg'}>
    <img alt={title} src={src} style={{ width: '100%', maxHeight: 280, objectFit: 'contain', display: 'block' }} /></a>}</div>;
}

export function EvidenceItem({ listing, item }: { listing: Listing; item: Evidence }) {
  const [history, setHistory] = useState(item.history);
  const [comment, setComment] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [map, showMap] = useState(false);
  const path = '/api/v1/properties/' + listing.id + '/gps/' + item.id + '/';
  const changed = listing.latitude !== item.selectedLatitude || listing.longitude !== item.selectedLongitude;
  async function decide(status: ReviewStatus) {
    setBusy(true);
    setError('');
    try {
      const row = await api.reviewEvidence(listing.id, item.id, status, comment);
      setHistory(prev => [row, ...prev]);
      setComment('');
    } catch { setError('Could not save the review. Try again.'); }
    finally { setBusy(false); }
  }
  return <article style={{ borderTop: '1px solid #ddd', paddingBlock: 12 }}>
    <strong>{history[0]?.status ?? (item.mismatch || item.mocked ? 'Flagged for review' : 'Pending')}</strong>
    <p style={{ color: item.mismatch ? '#a32b14' : '#176442' }}>
      {item.mismatch ? 'Location mismatch' : 'Location matches'} · {Math.round(item.distance)} m from selected pin at upload
    </p>
    {changed && <p role="alert">Property pin changed since upload. Recheck distance before accepting.</p>}
    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
      <Photo path={path + 'original'} title="Original" /><Photo path={path + 'watermarked'} title="Watermarked" />
    </div>
    <p>{item.address || 'Address unavailable'}<br />
      Captured {item.latitude}, {item.longitude} · ±{item.accuracy.toFixed(1)} m · {item.quality}<br />
      Property {listing.latitude}, {listing.longitude}
      {changed && <><br />At upload {item.selectedLatitude}, {item.selectedLongitude}</>}<br />
      Mock location signal · {item.mocked == null ? 'Unknown' : item.mocked ? 'Reported — check evidence' : 'Not reported'}</p>
    <p>Device {new Date(item.capturedAt).toLocaleString()}<br />
      GPS reading {new Date(item.readingAt).toLocaleString()}<br />
      Server receipt {new Date(item.receivedAt).toLocaleString()}</p>
    <button type="button" className="btn btn-secondary btn-sm" onClick={() => showMap(!map)}>{map ? 'Hide map' : 'Preview capture on map'}</button>
    {map && <GoogleMapsExplorer targetLat={item.latitude} targetLng={item.longitude} radiusMeters={item.accuracy}
      selectedLocality="GPS capture" records={[]} onSelectLocation={() => {}} />}
    <textarea style={{ width: '100%', marginBlock: 10 }} aria-label="Evidence comments" placeholder="Review comments"
      maxLength={2000} disabled={busy} value={comment} onChange={e => setComment(e.target.value)} />
    <div className="operation-actions">{(Object.keys(actions) as ReviewStatus[]).map(key =>
      <button type="button" className="btn btn-secondary btn-sm" disabled={busy} key={key} onClick={() => void decide(key)}>{actions[key]}</button>)}</div>
    {error && <p role="alert">{error}</p>}
    {history.map(h => <p key={h.id}>{new Date(h.reviewedAt).toLocaleString()} · {h.status} · {h.reviewerId}<br />{h.comments}</p>)}
  </article>;
}

export function GpsReview({ listing }: { listing: Listing }) {
  const [rows, setRows] = useState<Evidence[]>();
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let live = true;
    api.gpsEvidence(listing.id).then(data => { if (live) setRows(data); }).catch(() => { if (live) setFailed(true); });
    return () => { live = false; };
  }, [listing.id]);
  return <section className="review-section"><h4>GPS Photo Evidence</h4>
    {failed ? 'Evidence unavailable. Reopen this listing to retry.' : !rows ? 'Loading…' : !rows.length ? 'No GPS photos attached.' :
      <><p>Device signals do not verify title. Reviewing a photo does not publish the property.</p>
        {rows.map(item => <EvidenceItem key={item.id} listing={listing} item={item} />)}</>}
  </section>;
}
