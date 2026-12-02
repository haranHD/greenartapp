import { useEffect, useState } from 'react';
import { api, AdminDashboardSummary } from '../services/api';

export interface AdminOverviewViewProps {
  onNavigate: (tab: 'users' | 'sellers' | 'marketplace' | 'enquiries' | 'audit') => void;
}

export const AdminOverviewView: React.FC<AdminOverviewViewProps> = ({ onNavigate }) => {
  const [summary, setSummary] = useState<AdminDashboardSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadSummary = async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await api.getDashboardSummary();
      setSummary(data);
    } catch (err: any) {
      setError(err?.message || 'Unable to load dashboard statistics.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadSummary();
  }, []);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
      <div className="workspace-intro" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: '1rem' }}>
        <div>
          <div className="workspace-eyebrow">GREENART OPERATIONS OVERVIEW</div>
          <h1>Platform Operations & Governance</h1>
          <p className="workspace-description">
            Live database metrics across customer accounts, seller verification, property moderation, and buyer enquiries.
          </p>
        </div>
        <button type="button" className="btn btn-secondary" onClick={() => void loadSummary()} disabled={loading}>
          {loading ? 'Refreshing...' : '↻ Refresh Overview'}
        </button>
      </div>

      {error && (
        <div className="flash-banner flash-error" role="alert">
          <span>{error}</span>
          <button type="button" className="btn btn-sm" onClick={() => void loadSummary()}>Try again</button>
        </div>
      )}

      {loading && !summary ? (
        <p className="workspace-description">Loading live database overview...</p>
      ) : summary ? (
        <>
          <div className="kpi-grid">
            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('users')}>
              <div className="kpi-label">Customers (Active / Total)</div>
              <div className="kpi-value">{summary.activeCustomers} / {summary.totalCustomers}</div>
            </button>
            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('sellers')}>
              <div className="kpi-label">Verified / Pending / Suspended Sellers</div>
              <div className="kpi-value">{summary.verifiedSellers} / {summary.pendingSellerApplications} / {summary.suspendedSellers}</div>
            </button>
            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('marketplace')}>
              <div className="kpi-label">Published / Pending / Sold Properties</div>
              <div className="kpi-value">{summary.publishedProperties} / {summary.pendingPropertyApprovals} / {summary.soldProperties}</div>
            </button>
            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('enquiries')}>
              <div className="kpi-label">Open / Total Enquiries</div>
              <div className="kpi-value">{summary.openEnquiries} / {summary.totalEnquiries}</div>
            </button>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(280px, 1fr))', gap: '1rem' }}>
            <div className="card" style={{ padding: '1rem' }}>
              <h3 style={{ marginTop: 0 }}>Properties by Category</h3>
              {summary.categoryDistribution.length === 0 ? (
                <p className="workspace-description">No property records yet.</p>
              ) : (
                summary.categoryDistribution.map((c) => (
                  <div key={c.label} style={{ display: 'flex', justifyContent: 'space-between', padding: '4px 0', borderBottom: '1px solid #F1F5F9' }}>
                    <span>{c.label}</span>
                    <strong>{c.count}</strong>
                  </div>
                ))
              )}
            </div>

            <div className="card" style={{ padding: '1rem' }}>
              <h3 style={{ marginTop: 0 }}>Properties by District</h3>
              {summary.districtDistribution.length === 0 ? (
                <p className="workspace-description">No district records yet.</p>
              ) : (
                summary.districtDistribution.map((d) => (
                  <div key={d.label} style={{ display: 'flex', justifyContent: 'space-between', padding: '4px 0', borderBottom: '1px solid #F1F5F9' }}>
                    <span>{d.label}</span>
                    <strong>{d.count}</strong>
                  </div>
                ))
              )}
            </div>

            <div className="card" style={{ padding: '1rem' }}>
              <h3 style={{ marginTop: 0 }}>Listing Status Distribution</h3>
              {summary.statusDistribution.length === 0 ? (
                <p className="workspace-description">No listing statuses yet.</p>
              ) : (
                summary.statusDistribution.map((s) => (
                  <div key={s.label} style={{ display: 'flex', justifyContent: 'space-between', padding: '4px 0', borderBottom: '1px solid #F1F5F9' }}>
                    <span>{s.label}</span>
                    <strong>{s.count}</strong>
                  </div>
                ))
              )}
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(320px, 1fr))', gap: '1rem' }}>
            <div className="card" style={{ padding: '1rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <h3 style={{ margin: 0 }}>Recent Seller Queue</h3>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('sellers')}>Open</button>
              </div>
              {summary.recentSellerApplications.length === 0 ? (
                <p className="workspace-description">No seller applications.</p>
              ) : (
                summary.recentSellerApplications.map((a) => (
                  <div key={a.id} style={{ padding: '6px 0', borderBottom: '1px solid #F1F5F9', fontSize: '0.88rem' }}>
                    <strong>{a.applicantName}</strong> ({a.sellerType}) — <span>{a.status}</span>
                  </div>
                ))
              )}
            </div>

            <div className="card" style={{ padding: '1rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <h3 style={{ margin: 0 }}>Recent Property Submissions</h3>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('marketplace')}>Open</button>
              </div>
              {summary.recentProperties.length === 0 ? (
                <p className="workspace-description">No property submissions.</p>
              ) : (
                summary.recentProperties.map((p) => (
                  <div key={p.id} style={{ padding: '6px 0', borderBottom: '1px solid #F1F5F9', fontSize: '0.88rem' }}>
                    <strong>{p.title}</strong> ({p.locality}, {p.district}) — <span>{p.status}</span>
                  </div>
                ))
              )}
            </div>

            <div className="card" style={{ padding: '1rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                <h3 style={{ margin: 0 }}>Recent Buyer Enquiries</h3>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('enquiries')}>Open</button>
              </div>
              {summary.recentEnquiries.length === 0 ? (
                <p className="workspace-description">No enquiries yet.</p>
              ) : (
                summary.recentEnquiries.map((e) => (
                  <div key={e.id} style={{ padding: '6px 0', borderBottom: '1px solid #F1F5F9', fontSize: '0.88rem' }}>
                    <strong>{e.buyerName}</strong> on {e.listingTitle} — <span>{e.status}</span>
                  </div>
                ))
              )}
            </div>
          </div>
        </>
      ) : null}
    </div>
  );
};
