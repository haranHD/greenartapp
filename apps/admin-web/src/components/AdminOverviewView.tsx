import { useEffect, useState } from 'react';
import { api, AdminDashboardSummary } from '../services/api';
import {
  formatSellerType,
  formatStatusLabel,
  getStatusBadgeClass,
  normalizeEnquiryStatus,
  normalizeListingStatus,
  normalizeSellerStatus,
} from '../utils/enumLabels';

export interface AdminOverviewViewProps {
  adminName?: string;
  isApiConnected: boolean;
  pendingDocumentsCount: number | null;
  refreshKey?: number;
  onNavigate: (tab: 'users' | 'sellers' | 'marketplace' | 'documents' | 'enquiries' | 'audit') => void;
}

function formatInrCompact(amount: number): string {
  if (!Number.isFinite(amount) || amount <= 0) return '—';
  if (amount >= 10000000) return `₹${(amount / 10000000).toFixed(2)} Cr`;
  if (amount >= 100000) return `₹${(amount / 100000).toFixed(2)} L`;
  return `₹${amount.toLocaleString('en-IN')}`;
}

function formatShortDate(iso: string | null | undefined): string {
  if (!iso) return '—';
  const dt = new Date(iso);
  if (Number.isNaN(dt.getTime())) return '—';
  return dt.toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
}

const STATUS_CHART_COLORS: Record<string, string> = {
  Active: '#16764A',
  PendingReview: '#C9A227',
  NeedsChanges: '#65338D',
  Rejected: '#BA3838',
  Sold: '#49216B',
  Suspended: '#B88716',
  Draft: '#94A3B8',
  Archived: '#64748B',
};

export const AdminOverviewView: React.FC<AdminOverviewViewProps> = ({
  adminName,
  isApiConnected,
  pendingDocumentsCount,
  refreshKey = 0,
  onNavigate,
}) => {
  const [summary, setSummary] = useState<AdminDashboardSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [lastSyncedAt, setLastSyncedAt] = useState<Date | null>(null);

  const loadSummary = async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await api.getDashboardSummary();
      setSummary(data);
      setLastSyncedAt(new Date());
    } catch (err: any) {
      setError(err?.message || 'Unable to load dashboard statistics.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadSummary();
  }, [refreshKey]);

  const statusSegments = (summary?.statusDistribution ?? []).map((item) => {
    const normalized = normalizeListingStatus(item.label);
    return {
      key: item.label,
      label: formatStatusLabel(normalized),
      count: item.count,
      color: STATUS_CHART_COLORS[normalized] ?? '#74677F',
    };
  });
  const totalStatusCount = statusSegments.reduce((acc, s) => acc + s.count, 0);

  const maxCategoryCount = Math.max(1, ...(summary?.categoryDistribution ?? []).map((c) => c.count));
  const maxDistrictCount = Math.max(1, ...(summary?.districtDistribution ?? []).map((d) => d.count));

  const totalPendingApprovals =
    (summary?.pendingSellerApplications ?? 0) +
    (summary?.pendingPropertyApprovals ?? 0) +
    (pendingDocumentsCount ?? 0);

  // Compute SVG donut arc dasharrays
  const donutRadius = 46;
  const donutCircumference = 2 * Math.PI * donutRadius;
  let accumulatedOffset = 0;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
      {/* Compact Welcome Banner (118px) */}
      <section className="admin-welcome-banner" aria-label="Operations Summary">
        <svg className="admin-welcome-art" width="160" height="100" viewBox="0 0 160 100" fill="none" aria-hidden="true">
          <path d="M10 90H150" stroke="#FFFFFF" strokeWidth="1.5" />
          <rect x="24" y="34" width="32" height="56" stroke="#FFFFFF" strokeWidth="1.5" />
          <rect x="64" y="16" width="36" height="74" stroke="#C9A227" strokeWidth="1.5" />
          <rect x="108" y="46" width="28" height="44" stroke="#FFFFFF" strokeWidth="1.5" />
          <path d="M74 30H90M74 44H90M74 58H90" stroke="#C9A227" strokeWidth="1.5" />
        </svg>

        <div className="admin-welcome-content">
          <div className="admin-welcome-eyebrow">GREENART ADMINISTRATION</div>
          <h1 className="admin-welcome-title">Welcome, {adminName || 'Administrator'}</h1>
          <p className="admin-welcome-sub">
            Operational overview across customer accounts, seller verification, property moderation, and buyer enquiries.
          </p>
        </div>

        <div className="admin-welcome-status">
          <div className="admin-connectivity-pill">
            <span className={isApiConnected ? 'status-dot-pulse' : 'status-dot-offline'} />
            <span>{isApiConnected ? 'PostgreSQL & API Connected' : 'Service Offline'}</span>
          </div>
          {lastSyncedAt && (
            <span className="admin-sync-time">
              Last synced at {lastSyncedAt.toLocaleTimeString('en-IN', { hour: '2-digit', minute: '2-digit', second: '2-digit' })}
            </span>
          )}
        </div>
      </section>

      {error && (
        <div className="flash-banner flash-error" role="alert">
          <span>{error}</span>
          <button type="button" className="btn btn-sm" onClick={() => void loadSummary()}>Try again</button>
        </div>
      )}

      {loading && !summary ? (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }} aria-busy="true" aria-label="Loading dashboard">
          <div className="kpi-grid">
            {[1, 2, 3, 4].map((idx) => (
              <div key={idx} className="kpi-card">
                <div className="skeleton-box" style={{ height: '16px', width: '48%' }} />
                <div className="skeleton-box" style={{ height: '34px', width: '32%' }} />
                <div className="skeleton-box" style={{ height: '14px', width: '70%' }} />
              </div>
            ))}
          </div>
          <div className="analytics-grid">
            {[1, 2, 3].map((idx) => (
              <div key={idx} className="card" style={{ padding: '1.25rem' }}>
                <div className="skeleton-box" style={{ height: '140px', width: '100%' }} />
              </div>
            ))}
          </div>
        </div>
      ) : summary ? (
        <>
          {/* 4 Primary KPI Cards */}
          <div className="kpi-grid">
            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('users')}>
              <div className="kpi-top-row">
                <span className="kpi-label">Total Customers</span>
                <span className="kpi-icon-box kpi-icon-violet" aria-hidden="true">
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2" />
                    <circle cx="9" cy="7" r="4" />
                    <path d="M23 21v-2a4 4 0 0 0-3-3.87" />
                    <path d="M16 3.13a4 4 0 0 1 0 7.75" />
                  </svg>
                </span>
              </div>
              <div className="kpi-value">{summary.totalCustomers}</div>
              <div className="kpi-breakdown">{summary.activeCustomers} active accounts</div>
            </button>

            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('sellers')}>
              <div className="kpi-top-row">
                <span className="kpi-label">Verified Sellers</span>
                <span className="kpi-icon-box kpi-icon-green" aria-hidden="true">
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
                    <path d="m9 12 2 2 4-4" />
                  </svg>
                </span>
              </div>
              <div className="kpi-value">{summary.verifiedSellers}</div>
              <div className="kpi-breakdown">
                {summary.pendingSellerApplications} pending · {summary.suspendedSellers} suspended
              </div>
            </button>

            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('marketplace')}>
              <div className="kpi-top-row">
                <span className="kpi-label">Published Properties</span>
                <span className="kpi-icon-box kpi-icon-gold" aria-hidden="true">
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
                    <polyline points="9 22 9 12 15 12 15 22" />
                  </svg>
                </span>
              </div>
              <div className="kpi-value">{summary.publishedProperties}</div>
              <div className="kpi-breakdown">
                {summary.pendingPropertyApprovals} pending review · {summary.soldProperties} sold
              </div>
            </button>

            <button type="button" className="kpi-card" style={{ textAlign: 'left', cursor: 'pointer' }} onClick={() => onNavigate('enquiries')}>
              <div className="kpi-top-row">
                <span className="kpi-label">Open Enquiries</span>
                <span className="kpi-icon-box kpi-icon-indigo" aria-hidden="true">
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" />
                  </svg>
                </span>
              </div>
              <div className="kpi-value">{summary.openEnquiries}</div>
              <div className="kpi-breakdown">{summary.totalEnquiries} total buyer enquiries</div>
            </button>
          </div>

          {/* Analytics Section: Donut Chart + Category Bars + District Bars */}
          <div className="analytics-grid">
            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Listing Status Distribution</h3>
                <span className="overview-count-pill">{totalStatusCount}</span>
              </div>
              {statusSegments.length === 0 || totalStatusCount === 0 ? (
                <p className="workspace-description">No property listings recorded yet.</p>
              ) : (
                <div className="donut-wrap">
                  <svg width="124" height="124" viewBox="0 0 124 124" role="img" aria-label={`Listing status distribution across ${totalStatusCount} listings`}>
                    <circle cx="62" cy="62" r={donutRadius} fill="none" stroke="#F1EBF7" strokeWidth="14" />
                    {statusSegments.map((seg) => {
                      const dash = (seg.count / totalStatusCount) * donutCircumference;
                      const offset = donutCircumference - accumulatedOffset;
                      accumulatedOffset += dash;
                      return (
                        <circle
                          key={seg.key}
                          cx="62"
                          cy="62"
                          r={donutRadius}
                          fill="none"
                          stroke={seg.color}
                          strokeWidth="14"
                          strokeDasharray={`${dash} ${donutCircumference - dash}`}
                          strokeDashoffset={offset}
                          transform="rotate(-90 62 62)"
                        />
                      );
                    })}
                    <text x="62" y="59" textAnchor="middle" fontSize="20" fontWeight="800" fill="#191225">
                      {totalStatusCount}
                    </text>
                    <text x="62" y="75" textAnchor="middle" fontSize="10" fontWeight="600" fill="#74677F">
                      TOTAL
                    </text>
                  </svg>

                  <div className="donut-legend">
                    {statusSegments.map((seg) => (
                      <div key={seg.key} className="donut-legend-row">
                        <span className="donut-legend-label">
                          <span className="donut-dot" style={{ backgroundColor: seg.color }} />
                          <span>{seg.label}</span>
                        </span>
                        <span className="overview-count-pill">{seg.count}</span>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>

            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Property Category Distribution</h3>
              </div>
              {summary.categoryDistribution.length === 0 ? (
                <p className="workspace-description">No property categories recorded yet.</p>
              ) : (
                <div className="hbar-list">
                  {summary.categoryDistribution.map((c) => (
                    <div key={c.label} className="hbar-item">
                      <div className="hbar-header">
                        <span>{c.label}</span>
                        <span style={{ fontVariantNumeric: 'tabular-nums' }}>{c.count}</span>
                      </div>
                      <div className="hbar-track">
                        <div className="hbar-fill" style={{ width: `${Math.max(8, (c.count / maxCategoryCount) * 100)}%` }} />
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Property District Distribution</h3>
              </div>
              {summary.districtDistribution.length === 0 ? (
                <p className="workspace-description">No district records yet.</p>
              ) : (
                <div className="hbar-list">
                  {summary.districtDistribution.map((d) => (
                    <div key={d.label} className="hbar-item">
                      <div className="hbar-header">
                        <span>{d.label}</span>
                        <span style={{ fontVariantNumeric: 'tabular-nums' }}>{d.count}</span>
                      </div>
                      <div className="hbar-track">
                        <div className="hbar-fill hbar-fill-gold" style={{ width: `${Math.max(8, (d.count / maxDistrictCount) * 100)}%` }} />
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>

          {/* Pending Approval Workspace + Recent Seller & Enquiry Queues */}
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(320px, 1fr))', gap: '1rem' }}>
            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Pending Approval Workspace</h3>
                <span className="overview-count-pill">{totalPendingApprovals}</span>
              </div>
              {totalPendingApprovals === 0 ? (
                <p className="workspace-description" style={{ margin: '8px 0 0' }}>
                  All moderation queues are clear. No seller, property, or document approvals pending.
                </p>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '10px' }}>
                  <div className="approval-row">
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="kpi-icon-box kpi-icon-violet" style={{ width: '32px', height: '32px' }} aria-hidden="true">
                        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
                          <path d="M16 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2" />
                          <circle cx="8.5" cy="7" r="4" />
                          <polyline points="17 11 19 13 23 9" />
                        </svg>
                      </span>
                      <div>
                        <div style={{ fontWeight: 600, fontSize: '13.5px', color: '#191225' }}>Seller Applications</div>
                        <div style={{ fontSize: '12px', color: '#74677F' }}>Awaiting verification</div>
                      </div>
                    </div>
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="overview-count-pill">{summary.pendingSellerApplications}</span>
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('sellers')}>Review</button>
                    </div>
                  </div>

                  <div className="approval-row">
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="kpi-icon-box kpi-icon-gold" style={{ width: '32px', height: '32px' }} aria-hidden="true">
                        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
                          <path d="M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
                        </svg>
                      </span>
                      <div>
                        <div style={{ fontWeight: 600, fontSize: '13.5px', color: '#191225' }}>Property Submissions</div>
                        <div style={{ fontSize: '12px', color: '#74677F' }}>Pending marketplace review</div>
                      </div>
                    </div>
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="overview-count-pill">{summary.pendingPropertyApprovals}</span>
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('marketplace')}>Review</button>
                    </div>
                  </div>

                  <div className="approval-row">
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="kpi-icon-box kpi-icon-indigo" style={{ width: '32px', height: '32px' }} aria-hidden="true">
                        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
                          <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z" />
                          <polyline points="14 2 14 8 20 8" />
                        </svg>
                      </span>
                      <div>
                        <div style={{ fontWeight: 600, fontSize: '13.5px', color: '#191225' }}>Document Reviews</div>
                        <div style={{ fontSize: '12px', color: '#74677F' }}>Supporting evidence queue</div>
                      </div>
                    </div>
                    <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                      <span className="overview-count-pill">{pendingDocumentsCount ?? '—'}</span>
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('documents')}>Review</button>
                    </div>
                  </div>
                </div>
              )}
            </div>

            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Recent Seller Applications</h3>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('sellers')}>View All</button>
              </div>
              {summary.recentSellerApplications.length === 0 ? (
                <p className="workspace-description">No seller applications submitted yet.</p>
              ) : (
                summary.recentSellerApplications.map((a) => {
                  const normalized = normalizeSellerStatus(a.status);
                  return (
                    <div key={a.id} className="overview-list-row">
                      <div className="overview-row-main">
                        <span className="overview-row-title">{a.applicantName}</span>
                        <span className="overview-row-sub">
                          {formatSellerType(a.sellerType)} · {formatShortDate(a.submittedAtUtc)}
                        </span>
                      </div>
                      <div style={{ display: 'flex', alignItems: 'center', gap: '8px', flexShrink: 0 }}>
                        <span className={getStatusBadgeClass(normalized)}>{formatStatusLabel(normalized)}</span>
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('sellers')}>Review</button>
                      </div>
                    </div>
                  );
                })
              )}
            </div>

            <div className="card" style={{ padding: '1.25rem' }}>
              <div className="overview-card-header">
                <h3>Recent Buyer Enquiries</h3>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('enquiries')}>View All</button>
              </div>
              {summary.recentEnquiries.length === 0 ? (
                <p className="workspace-description">No buyer enquiries recorded yet.</p>
              ) : (
                summary.recentEnquiries.map((e) => {
                  const normalized = normalizeEnquiryStatus(e.status);
                  return (
                    <div key={e.id} className="overview-list-row">
                      <div className="overview-row-main">
                        <span className="overview-row-title">{e.buyerName}</span>
                        <span className="overview-row-sub">
                          {e.listingTitle} · {formatShortDate(e.submittedAtUtc)}
                        </span>
                      </div>
                      <span className={getStatusBadgeClass(normalized)}>{formatStatusLabel(normalized)}</span>
                    </div>
                  );
                })
              )}
            </div>
          </div>

          {/* Recent Property Submissions Table */}
          <div className="card" style={{ padding: '1.25rem' }}>
            <div className="overview-card-header">
              <h3>Recent Property Submissions</h3>
              <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('marketplace')}>View All</button>
            </div>
            {summary.recentProperties.length === 0 ? (
              <p className="workspace-description">No property submissions recorded yet.</p>
            ) : (
              <div style={{ overflowX: 'auto' }}>
                <table className="enterprise-table">
                  <thead>
                    <tr>
                      <th>Property</th>
                      <th>Location</th>
                      <th>Asking Price</th>
                      <th>Status</th>
                      <th>Submitted</th>
                      <th style={{ textAlign: 'right' }}>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {summary.recentProperties.map((p) => {
                      const normalized = normalizeListingStatus(p.status);
                      return (
                        <tr key={p.id}>
                          <td>
                            <div style={{ display: 'flex', alignItems: 'center', gap: '10px' }}>
                              <span className="property-thumb-placeholder" aria-hidden="true">
                                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
                                  <rect x="3" y="3" width="18" height="18" rx="2" />
                                  <circle cx="8.5" cy="8.5" r="1.5" />
                                  <polyline points="21 15 16 10 5 21" />
                                </svg>
                              </span>
                              <span style={{ fontWeight: 600, color: '#191225' }}>{p.title}</span>
                            </div>
                          </td>
                          <td style={{ color: '#4E415C' }}>{p.locality}, {p.district}</td>
                          <td style={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums', color: '#191225' }}>
                            {formatInrCompact(p.askingPriceTotal)}
                          </td>
                          <td>
                            <span className={getStatusBadgeClass(normalized)}>{formatStatusLabel(normalized)}</span>
                          </td>
                          <td style={{ color: '#74677F', fontVariantNumeric: 'tabular-nums' }}>
                            {formatShortDate(p.createdAtUtc)}
                          </td>
                          <td style={{ textAlign: 'right' }}>
                            <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('marketplace')}>
                              View Details
                            </button>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </>
      ) : null}
    </div>
  );
};
