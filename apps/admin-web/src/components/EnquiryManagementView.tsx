import { useEffect, useState } from 'react';
import {
  api,
  AdminEnquiryDto,
  AdminEnquiryQueueResponse,
  EnquiryStatusType,
} from '../services/api';

export const EnquiryManagementView: React.FC = () => {
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [searchText, setSearchText] = useState<string>('');
  const [data, setData] = useState<AdminEnquiryQueueResponse | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const loadEnquiries = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.getAdminEnquiries({ status: statusFilter || undefined, pageSize: 50 });
      setData(res);
    } catch (err: any) {
      setError(err?.message || 'Unable to load property enquiries.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadEnquiries();
  }, [statusFilter]);

  const handleStatusChange = async (id: string, status: EnquiryStatusType) => {
    setError(null);
    try {
      const updated = await api.updateAdminEnquiryStatus(id, status);
      setData((prev) =>
        prev ? { ...prev, items: prev.items.map((item) => (item.id === id ? updated : item)) } : prev
      );
      await loadEnquiries();
    } catch (err: any) {
      setError(err?.message || 'Unable to update enquiry status.');
    }
  };

  const filteredItems: AdminEnquiryDto[] = (data?.items || []).filter((item) => {
    if (!searchText.trim()) return true;
    const q = searchText.trim().toLowerCase();
    return (
      item.listingTitle.toLowerCase().includes(q) ||
      item.buyerName.toLowerCase().includes(q) ||
      item.sellerName.toLowerCase().includes(q) ||
      item.listingLocality.toLowerCase().includes(q)
    );
  });

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="workspace-intro">
        <div className="workspace-eyebrow">MARKETPLACE GOVERNANCE</div>
        <h1>Buyer Enquiry Management</h1>
        <p className="workspace-description">
          Monitor buyer enquiries across published listings, review buyer and seller context, and moderate spam or duplicate enquiries.
        </p>
      </div>

      {data && (
        <div className="kpi-grid">
          <div className="kpi-card">
            <div className="kpi-label">Total Enquiries</div>
            <div className="kpi-value">{data.totalCount}</div>
          </div>
          <div className="kpi-card">
            <div className="kpi-label">Submitted</div>
            <div className="kpi-value">{data.submittedCount}</div>
          </div>
          <div className="kpi-card">
            <div className="kpi-label">Contacted</div>
            <div className="kpi-value">{data.contactedCount}</div>
          </div>
          <div className="kpi-card">
            <div className="kpi-label">Closed / Spam</div>
            <div className="kpi-value">{data.closedCount} / {data.spamCount}</div>
          </div>
        </div>
      )}

      <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', alignItems: 'center' }}>
        {(['', 'Submitted', 'Contacted', 'Closed', 'Spam'] as const).map((status) => (
          <button
            key={status || 'ALL'}
            type="button"
            className={`btn ${statusFilter === status ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setStatusFilter(status)}
          >
            {status || 'All'}
          </button>
        ))}
        <input
          type="text"
          value={searchText}
          onChange={(e) => setSearchText(e.target.value)}
          placeholder="Filter by property, buyer, or seller..."
          style={{ padding: '0.45rem 0.75rem', borderRadius: '6px', border: '1px solid #CBD5E1', minWidth: '240px' }}
        />
        <button type="button" className="btn btn-secondary" onClick={() => void loadEnquiries()}>
          Refresh
        </button>
      </div>

      {error && (
        <div className="flash-banner flash-error" role="alert">
          <span>{error}</span>
        </div>
      )}

      {loading ? (
        <p className="workspace-description">Loading enquiries...</p>
      ) : filteredItems.length === 0 ? (
        <div className="card" style={{ padding: '1.5rem' }}>
          <p className="workspace-description">No enquiries match the selected filter.</p>
        </div>
      ) : (
        <div className="card" style={{ overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid #E2E8F0', fontSize: '0.8rem', color: '#64748B' }}>
                <th style={{ padding: '12px 14px' }}>Property</th>
                <th style={{ padding: '12px 14px' }}>Buyer</th>
                <th style={{ padding: '12px 14px' }}>Seller</th>
                <th style={{ padding: '12px 14px' }}>Message</th>
                <th style={{ padding: '12px 14px' }}>Status</th>
                <th style={{ padding: '12px 14px' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {filteredItems.map((item) => (
                <tr key={item.id} style={{ borderBottom: '1px solid #F1F5F9' }}>
                  <td style={{ padding: '12px 14px' }}>
                    <div style={{ fontWeight: 600 }}>{item.listingTitle}</div>
                    <div style={{ fontSize: '0.8rem', color: '#64748B' }}>{item.listingLocality}, {item.listingDistrict}</div>
                  </td>
                  <td style={{ padding: '12px 14px' }}>
                    <div style={{ fontWeight: 600 }}>{item.buyerName}</div>
                    {item.buyerPhone && <div style={{ fontSize: '0.8rem', color: '#64748B' }}>{item.buyerPhone}</div>}
                  </td>
                  <td style={{ padding: '12px 14px' }}>{item.sellerName}</td>
                  <td style={{ padding: '12px 14px', maxWidth: '280px', fontSize: '0.85rem' }}>
                    {item.message}
                    {item.offeredPriceTotal != null && (
                      <div style={{ fontWeight: 700, color: '#B45309', marginTop: '2px' }}>
                        Offer: ₹{Number(item.offeredPriceTotal).toLocaleString('en-IN')}
                      </div>
                    )}
                  </td>
                  <td style={{ padding: '12px 14px', fontWeight: 700 }}>{item.status}</td>
                  <td style={{ padding: '12px 14px', display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                    {item.status !== 'Closed' && (
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => void handleStatusChange(item.id, 'Closed')}>
                        Close
                      </button>
                    )}
                    {item.status !== 'Spam' && (
                      <button
                        type="button"
                        className="btn btn-sm"
                        style={{ background: '#DC2626', color: '#FFFFFF' }}
                        onClick={() => void handleStatusChange(item.id, 'Spam')}
                      >
                        Mark Spam
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
};
