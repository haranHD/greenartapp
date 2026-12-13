import { useEffect, useState } from 'react';
import {
  api,
  SellerApplicationDetailResponse,
  SellerApplicationQueueItem,
} from '../services/api';
import {
  formatSellerType,
  formatStatusLabel,
  getStatusBadgeClass,
  normalizeSellerStatus,
} from '../utils/enumLabels';

export const SellerVerificationView: React.FC = () => {
  const [statusFilter, setStatusFilter] = useState<string>('PendingReview');
  const [items, setItems] = useState<SellerApplicationQueueItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [selectedDetail, setSelectedDetail] = useState<SellerApplicationDetailResponse | null>(null);
  const [feedbackInput, setFeedbackInput] = useState('');
  const [reviewNotesInput, setReviewNotesInput] = useState('');
  const [submitting, setSubmitting] = useState(false);

  const pending = normalizeSellerStatus(selectedDetail?.application.status) === 'PendingReview';
  const [decisionError, setDecisionError] = useState<string | null>(null);

  const loadQueue = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.getSellerApplications(statusFilter || undefined);
      setItems(res.items || []);
    } catch (err: any) {
      setError(err?.message || 'Unable to load seller applications.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadQueue();
  }, [statusFilter]);

  const openDetail = async (id: string) => {
    setError(null);
    try {
      const detail = await api.getSellerApplicationDetail(id);
      setDecisionError(null);
      setSelectedDetail(detail);
      requestAnimationFrame(() => document.getElementById('seller-review')?.scrollIntoView({ block: 'start' }));
      setFeedbackInput(detail.application.applicantFeedback || '');
      setReviewNotesInput(detail.reviewNotes || '');
    } catch (err: any) {
      setError(err?.message || 'Unable to load application details.');
    }
  };

  const handleDecision = async (decision: 'Approved' | 'Rejected' | 'NeedsInformation') => {
    if (!selectedDetail || !pending || submitting) return;
    if (decision !== 'Approved' && !feedbackInput.trim()) {
      setDecisionError('Please provide feedback explaining the rejection or requested corrections.');
      return;
    }

    setSubmitting(true);
    setDecisionError(null);
    try {
      await api.reviewSellerApplication(selectedDetail.application.id, {
        decision,
        applicantFeedback: feedbackInput.trim() || undefined,
        reviewNotes: reviewNotesInput.trim() || undefined,
        version: selectedDetail.application.version,
      });
      setSelectedDetail(null);
      await loadQueue();
    } catch (err: any) {
      setDecisionError(err?.message || 'Unable to submit seller review decision.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleSuspend = async (userId: string) => {
    if (submitting) return;
    const reason = window.prompt('Enter suspension reason for this verified seller:');
    if (!reason || !reason.trim()) return;
    setSubmitting(true);
    setError(null);
    try {
      await api.suspendSeller(userId, reason.trim());
      setSelectedDetail(null);
      await loadQueue();
    } catch (err: any) {
      setError(err?.message || 'Unable to suspend seller.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleReinstate = async (userId: string) => {
    if (submitting) return;
    const reason = window.prompt('Enter reinstatement reason for this suspended seller:');
    if (!reason || !reason.trim()) return;
    setSubmitting(true);
    setError(null);
    try {
      await api.reinstateSeller(userId, reason.trim());
      setSelectedDetail(null);
      await loadQueue();
    } catch (err: any) {
      setError(err?.message || 'Unable to reinstate seller.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="workspace-intro">
        <div className="workspace-eyebrow">SELLER ONBOARDING & GOVERNANCE</div>
        <h1>Seller Verification Queue</h1>
        <p className="workspace-description">
          Review customer seller applications, verify ownership/RERA credentials, and manage approved seller status.
        </p>
      </div>

      <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', alignItems: 'center' }}>
        {(['PendingReview', 'Approved', 'Rejected', 'NeedsInformation', 'Suspended', ''] as const).map((status) => (
          <button
            key={status || 'ALL'}
            type="button"
            className={`btn ${statusFilter === status ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setStatusFilter(status)}
          >
            {status ? formatStatusLabel(status) : 'All Applications'}
          </button>
        ))}
        <button type="button" className="btn btn-secondary" onClick={() => void loadQueue()}>
          Refresh
        </button>
      </div>

      {error && (
        <div className="flash-banner flash-error" role="alert">
          <span>{error}</span>
        </div>
      )}

      {loading ? (
        <p className="workspace-description">Loading seller applications...</p>
      ) : items.length === 0 ? (
        <div className="card" style={{ padding: '1.5rem' }}>
          <p className="workspace-description">No seller applications match the selected filter.</p>
        </div>
      ) : (
        <div className="card" style={{ overflowX: 'auto' }}>
          <table className="enterprise-table">
            <thead>
              <tr style={{ borderBottom: '1px solid #E2E8F0', fontSize: '0.8rem', color: '#64748B' }}>
                <th style={{ padding: '12px 14px' }}>Applicant</th>
                <th style={{ padding: '12px 14px' }}>Seller Type</th>
                <th style={{ padding: '12px 14px' }}>Submitted</th>
                <th style={{ padding: '12px 14px' }}>Status</th>
                <th style={{ padding: '12px 14px' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => {
                const normalizedStatus = normalizeSellerStatus(item.status);
                return (
                  <tr key={item.id} style={{ borderBottom: '1px solid #F1F5F9' }}>
                    <td style={{ padding: '12px 14px', fontWeight: 600 }}>{item.applicantName}</td>
                    <td style={{ padding: '12px 14px' }}>{formatSellerType(item.sellerType)}</td>
                    <td style={{ padding: '12px 14px', fontSize: '0.85rem', color: '#64748B' }}>
                      {new Date(item.submittedAtUtc).toLocaleString('en-IN')}
                    </td>
                    <td style={{ padding: '12px 14px' }}>
                      <span className={getStatusBadgeClass(normalizedStatus)}>
                        {formatStatusLabel(normalizedStatus)}
                      </span>
                    </td>
                    <td style={{ padding: '12px 14px', display: 'flex', gap: '0.5rem' }}>
                      <button type="button" className="btn btn-secondary btn-sm" disabled={submitting} onClick={() => void openDetail(item.id)}>
                        Inspect
                      </button>
                      {normalizedStatus === 'Approved' && (
                        <button type="button" className="btn btn-sm" onClick={() => void handleSuspend(item.userId)}>
                          Suspend
                        </button>
                      )}
                      {normalizedStatus === 'Suspended' && (
                        <button type="button" className="btn btn-primary btn-sm" onClick={() => void handleReinstate(item.userId)}>
                          Reinstate
                        </button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {selectedDetail && (
        <div id="seller-review" className="card" style={{ scrollMarginTop: '5rem', overflowWrap: 'anywhere', padding: '1.5rem', border: '1px solid #CBD5E1', display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <h2 style={{ margin: 0 }}>Application: {selectedDetail.application.details.applicantName}</h2>
            <button type="button" className="btn btn-secondary btn-sm" disabled={submitting} onClick={() => setSelectedDetail(null)}>
              Close
            </button>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(220px, 100%), 1fr))', gap: '0.75rem', fontSize: '0.9rem' }}>
            <div><strong>Seller Type:</strong> {formatSellerType(selectedDetail.application.details.sellerType)}</div>
            <div><strong>Contact:</strong> {selectedDetail.application.details.contactInformation}</div>
            <div><strong>District:</strong> {selectedDetail.application.details.operatingDistrict}</div>
            <div><strong>Locality:</strong> {selectedDetail.application.details.operatingLocality || '—'}</div>
            <div><strong>Business / Docs:</strong> {selectedDetail.application.details.businessDetails || '—'}</div>
            <div><strong>Authorisation / RERA:</strong> {selectedDetail.application.details.authorisationInformation || '—'}</div>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem', marginTop: '0.5rem' }}>
            <label htmlFor="seller-feedback" style={{ fontSize: '0.85rem', fontWeight: 600 }}>Message to seller {pending && '(required for rejection or corrections)'}</label>
            <textarea
              id="seller-feedback"
              readOnly={!pending || submitting}
              maxLength={1000}
              rows={3}
              value={feedbackInput}
              onChange={(e) => setFeedbackInput(e.target.value)}
              placeholder="Explain any missing documents or rejection reason..."
              style={{ width: '100%', padding: '0.5rem', borderRadius: '6px', border: '1px solid #CBD5E1' }}
            />
            <label style={{ fontSize: '0.85rem', fontWeight: 600 }}>Internal Review Notes (optional)</label>
            <input
              readOnly={!pending || submitting}
              maxLength={2000}
              type="text"
              value={reviewNotesInput}
              onChange={(e) => setReviewNotesInput(e.target.value)}
              placeholder="Internal verification note"
              style={{ width: '100%', padding: '0.5rem', borderRadius: '6px', border: '1px solid #CBD5E1' }}
            />
          </div>

          {decisionError && <div className="flash-banner flash-error" role="alert">{decisionError}</div>}
          {pending && (
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(180px, 100%), 1fr))', gap: '0.5rem', marginTop: '0.5rem' }}>
              <button type="button" className="btn btn-primary" disabled={submitting} onClick={() => void handleDecision('Approved')}>
                Approve Seller
              </button>
              <button type="button" className="btn btn-secondary" disabled={submitting} onClick={() => void handleDecision('NeedsInformation')}>
                Request Corrections
              </button>
              <button
                type="button"
                className="btn"
                style={{ background: '#DC2626', color: '#FFFFFF' }}
                disabled={submitting}
                onClick={() => void handleDecision('Rejected')}
              >
                Reject Application
              </button>
            </div>
          )}
        </div>
      )}
    </div>
  );
};
