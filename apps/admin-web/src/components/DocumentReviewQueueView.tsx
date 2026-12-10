import { useEffect, useState } from 'react';
import { DOCUMENT_TYPE_LABELS, DocumentStatus, DocumentSubmission } from '@greenart/shared-types';
import { api } from '../services/api';

type ReviewDecision = DocumentStatus.Verified | DocumentStatus.Rejected;

export function DocumentReviewQueueView({ onReviewed, refreshKey }: { onReviewed: () => void; refreshKey: number }) {
  const [documents, setDocuments] = useState<DocumentSubmission[]>([]);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [reload, setReload] = useState(0);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState('');
  const [actionError, setActionError] = useState('');
  const [busy, setBusy] = useState(false);
  const [review, setReview] = useState<{ id: string; decision: ReviewDecision } | null>(null);
  const [notes, setNotes] = useState('');

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setLoadError('');
    api.getTitleDocuments(page, controller.signal)
      .then(result => {
        if (controller.signal.aborted) return;
        setDocuments(result.items);
        setHasMore(result.hasMore);
      })
      .catch(error => { if (!controller.signal.aborted) setLoadError(error.message); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [page, reload, refreshKey]);

  async function download(doc: DocumentSubmission) {
    setActionError('');
    try {
      const objectUrl = await api.fetchAuthorizedMediaObjectUrl(`/api/v1/admin/documents/${doc.id}/file`);
      const link = document.createElement('a');
      link.href = objectUrl;
      link.download = doc.fileName;
      link.click();
      setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
    } catch (error) {
      setActionError(error instanceof Error ? error.message : 'Could not download this PDF.');
    }
  }

  function startReview(id: string, decision: ReviewDecision) {
    setNotes('');
    setActionError('');
    setReview({ id, decision });
  }

  async function submitReview() {
    if (!review) return;
    setBusy(true);
    setActionError('');
    try {
      const saved = await api.reviewTitleDocument(review.id, review.decision, notes.trim());
      setDocuments(current => current.map(doc => doc.id === saved.id ? saved : doc));
      setReview(null);
      onReviewed();
    } catch (error) {
      setActionError(error instanceof Error ? error.message : 'Could not save the review.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="operations-view" aria-labelledby="document-review-title">
      <div className="workspace-intro">
        <h1 id="document-review-title">Document Review</h1>
        <p className="workspace-description">Review PDFs submitted through the Title Vault and record your decision.</p>
      </div>

      {loading && <p role="status">Loading submitted documents…</p>}
      {loadError && <div className="flash-banner flash-error" role="alert"><span>{loadError}</span><button className="btn btn-sm" onClick={() => setReload(value => value + 1)}>Retry</button></div>}
      {actionError && !review && <p role="alert" className="flash-banner flash-error">{actionError}</p>}
      {!loading && !loadError && (
        <>
          {documents.length === 0 ? <p>No documents have been submitted.</p> : (
            <div role="region" aria-label="Submitted documents" tabIndex={0} style={{ overflowX: 'auto' }}>
              <table className="enterprise-table" style={{ minWidth: 760 }}>
                <thead>
                  <tr><th>Document</th><th>Type</th><th>Submitted by</th><th>Status</th><th>Actions</th></tr>
                </thead>
                <tbody>
                  {documents.map(doc => (
                    <tr key={doc.id}>
                      <td>
                        <strong>{doc.fileName}</strong>
                        <div>{new Date(doc.submittedAt).toLocaleDateString()}</div>
                        <code title={doc.fileChecksumSha256}>{doc.fileChecksumSha256.slice(0, 16)}…</code>
                      </td>
                      <td>{DOCUMENT_TYPE_LABELS[doc.documentType]}</td>
                      <td>
                        {doc.uploaderName}
                        <div>{[doc.locality, doc.district, doc.surveyNumber].filter(Boolean).join(' · ')}</div>
                      </td>
                      <td>
                        <strong>{doc.status}</strong>
                        {doc.reviewedAt && <div>{doc.reviewedBy} · {new Date(doc.reviewedAt).toLocaleDateString()}</div>}
                        {doc.reviewNotes && <div>{doc.reviewNotes}</div>}
                      </td>
                      <td>
                        <button className="btn btn-sm" onClick={() => void download(doc)}>Download PDF</button>
                        {doc.status === DocumentStatus.Pending && (
                          <>
                            <button className="btn btn-sm" onClick={() => startReview(doc.id, DocumentStatus.Verified)}>Verify</button>
                            <button className="btn btn-sm btn-danger" onClick={() => startReview(doc.id, DocumentStatus.Rejected)}>Reject</button>
                          </>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {(page > 1 || hasMore) && (
            <div className="dashboard-actions">
              <button className="btn btn-sm" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
              <span>Page {page}</span>
              <button className="btn btn-sm" disabled={!hasMore} onClick={() => setPage(page + 1)}>Next</button>
            </div>
          )}
        </>
      )}

      {review && (
        <div className="modal-backdrop">
          <div className="modal-dialog" role="dialog" aria-modal="true" aria-labelledby="review-dialog-title">
            <div className="modal-header"><h3 id="review-dialog-title">{review.decision === DocumentStatus.Rejected ? 'Reject document' : 'Verify document'}</h3></div>
            <form onSubmit={event => { event.preventDefault(); void submitReview(); }}>
              <div className="modal-body">
                <label htmlFor="review-notes" className="form-label">{review.decision === DocumentStatus.Rejected ? 'Reason for rejection' : 'Review notes (optional)'}</label>
                <textarea id="review-notes" className="text-input" rows={4} autoFocus maxLength={1000} value={notes} onChange={event => setNotes(event.target.value)} />
                {actionError && <p role="alert">{actionError}</p>}
              </div>
              <div className="modal-footer">
                <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => { setActionError(''); setReview(null); }}>Cancel</button>
                <button type="submit" className="btn btn-primary" disabled={busy || (review.decision === DocumentStatus.Rejected && !notes.trim())}>Save decision</button>
              </div>
            </form>
          </div>
        </div>
      )}
    </section>
  );
}
