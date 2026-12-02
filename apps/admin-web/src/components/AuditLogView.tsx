import { useEffect, useState } from 'react';
import { api, AdminAuditEntry } from '../services/api';

export const AuditLogView: React.FC = () => {
  const [entityType, setEntityType] = useState<string>('');
  const [items, setItems] = useState<AdminAuditEntry[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const loadAudit = async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.getAuditLog(entityType || undefined, 1, 50);
      setItems(res.items || []);
    } catch (err: any) {
      setError(err?.message || 'Unable to load audit log.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void loadAudit();
  }, [entityType]);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="workspace-intro">
        <div className="workspace-eyebrow">COMPLIANCE & GOVERNANCE</div>
        <h1>Audit & Activity Logs</h1>
        <p className="workspace-description">
          Read-only chronological record of seller verifications, property moderation actions, and enquiry status updates.
        </p>
      </div>

      <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
        {(['', 'Property', 'Seller', 'Enquiry'] as const).map((type) => (
          <button
            key={type || 'ALL'}
            type="button"
            className={`btn ${entityType === type ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setEntityType(type)}
          >
            {type || 'All Events'}
          </button>
        ))}
        <button type="button" className="btn btn-secondary" onClick={() => void loadAudit()}>
          Refresh
        </button>
      </div>

      {error && (
        <div className="flash-banner flash-error" role="alert">
          <span>{error}</span>
        </div>
      )}

      {loading ? (
        <p className="workspace-description">Loading audit history...</p>
      ) : items.length === 0 ? (
        <div className="card" style={{ padding: '1.5rem' }}>
          <p className="workspace-description">No audit events recorded for this filter.</p>
        </div>
      ) : (
        <div className="card" style={{ overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid #E2E8F0', fontSize: '0.8rem', color: '#64748B' }}>
                <th style={{ padding: '12px 14px' }}>Timestamp</th>
                <th style={{ padding: '12px 14px' }}>Entity</th>
                <th style={{ padding: '12px 14px' }}>Action</th>
                <th style={{ padding: '12px 14px' }}>Transition</th>
                <th style={{ padding: '12px 14px' }}>Details</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.id} style={{ borderBottom: '1px solid #F1F5F9', fontSize: '0.85rem' }}>
                  <td style={{ padding: '10px 14px', color: '#64748B' }}>
                    {new Date(item.timestampUtc).toLocaleString('en-IN')}
                  </td>
                  <td style={{ padding: '10px 14px' }}>
                    <strong>{item.entityType}</strong>
                    <div style={{ fontSize: '0.75rem', color: '#64748B', fontFamily: 'monospace' }}>{item.entityId}</div>
                  </td>
                  <td style={{ padding: '10px 14px', fontWeight: 600 }}>{item.action}</td>
                  <td style={{ padding: '10px 14px' }}>
                    {item.previousStatus ? `${item.previousStatus} → ${item.newStatus}` : item.newStatus || '—'}
                  </td>
                  <td style={{ padding: '10px 14px', maxWidth: '300px' }}>{item.detail || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
};
