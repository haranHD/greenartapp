import { useState } from 'react';
import { api, AdminSessionUser } from '../services/api';

interface AdminLoginPageProps {
  onLoginSuccess: (admin: AdminSessionUser) => void;
  sessionMessage?: string | null;
}

export const AdminLoginPage = ({
  onLoginSuccess,
  sessionMessage,
}: AdminLoginPageProps) => {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(sessionMessage ?? null);

  const handleSubmit = async (e: { preventDefault: () => void }) => {
    e.preventDefault();
    const trimmedEmail = email.trim();
    if (!trimmedEmail || !password) {
      setError('Please enter your administrator email address and password.');
      return;
    }

    setLoading(true);
    setError(null);
    try {
      const admin = await api.adminLogin(trimmedEmail, password);
      setPassword('');
      onLoginSuccess(admin);
    } catch (err: any) {
      setError(err?.message || 'Unable to verify administrator credentials.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="admin-login-shell">
      <div className="admin-login-brand-panel">
        <div className="admin-login-brand-inner">
          <div className="admin-login-logo-row">
            <div className="admin-login-logo-mark" aria-hidden="true">
              <svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="#C9A227" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round">
                <path d="M3 21h18" />
                <path d="M5 21V7l7-4 7 4v14" />
                <path d="M9 21v-6h6v6" />
                <path d="M9 10h.01" />
                <path d="M15 10h.01" />
              </svg>
            </div>
            <div>
              <span className="admin-login-brand-name">GREENART</span>
              <span className="admin-login-brand-sub">PROPERTIES</span>
            </div>
          </div>

          <div className="admin-login-artwork" aria-hidden="true">
            <svg viewBox="0 0 360 180" fill="none" className="admin-login-svg">
              <line x1="20" y1="158" x2="340" y2="158" stroke="rgba(201,162,39,0.45)" strokeWidth="1.2" />
              <rect x="44" y="72" width="64" height="86" stroke="rgba(255,255,255,0.22)" strokeWidth="1.2" />
              <rect x="128" y="34" width="96" height="124" stroke="rgba(201,162,39,0.55)" strokeWidth="1.3" />
              <rect x="244" y="58" width="72" height="100" stroke="rgba(255,255,255,0.22)" strokeWidth="1.2" />
              <line x1="152" y1="58" x2="200" y2="58" stroke="rgba(255,255,255,0.28)" strokeWidth="1" />
              <line x1="152" y1="80" x2="200" y2="80" stroke="rgba(255,255,255,0.28)" strokeWidth="1" />
              <line x1="152" y1="102" x2="200" y2="102" stroke="rgba(255,255,255,0.28)" strokeWidth="1" />
              <line x1="62" y1="96" x2="90" y2="96" stroke="rgba(255,255,255,0.2)" strokeWidth="1" />
              <line x1="262" y1="84" x2="298" y2="84" stroke="rgba(255,255,255,0.2)" strokeWidth="1" />
            </svg>
          </div>

          <div className="admin-login-copy">
            <span className="admin-login-gold-rule" />
            <h1 className="admin-login-portal-title">Administration Portal</h1>
            <p className="admin-login-portal-desc">
              Centralized governance for seller verification, property moderation, buyer enquiries, and marketplace audit oversight.
            </p>
          </div>
        </div>
      </div>

      <div className="admin-login-form-panel">
        <div className="admin-login-card">
          <div className="admin-login-card-header">
            <p className="admin-login-eyebrow">AUTHORIZED ACCESS</p>
            <h2 className="admin-login-heading">Sign in to Admin Console</h2>
            <p className="admin-login-subheading">
              Enter your verified administrator credentials to continue.
            </p>
          </div>

          {error && (
            <div className="admin-login-error" role="alert">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
                <circle cx="12" cy="12" r="10" />
                <line x1="12" y1="8" x2="12" y2="12" />
                <line x1="12" y1="16" x2="12.01" y2="16" />
              </svg>
              <span>{error}</span>
            </div>
          )}

          <form onSubmit={handleSubmit} className="admin-login-form" noValidate>
            <div className="admin-login-field">
              <label htmlFor="admin-email" className="admin-login-label">
                Administrator Email
              </label>
              <input
                id="admin-email"
                type="email"
                autoComplete="email"
                className="admin-login-input"
                placeholder="admin@greenart.group"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                disabled={loading}
                required
              />
            </div>

            <div className="admin-login-field">
              <label htmlFor="admin-password" className="admin-login-label">
                Password
              </label>
              <div className="admin-login-password-wrap">
                <input
                  id="admin-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  className="admin-login-input admin-login-input-password"
                  placeholder="Enter your password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  disabled={loading}
                  required
                />
                <button
                  type="button"
                  className="admin-login-toggle-pwd"
                  onClick={() => setShowPassword((prev) => !prev)}
                  disabled={loading}
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                >
                  {showPassword ? 'Hide' : 'Show'}
                </button>
              </div>
            </div>

            <button
              type="submit"
              className="admin-login-submit"
              disabled={loading}
            >
              {loading ? 'Verifying Credentials...' : 'Sign In'}
            </button>
          </form>

          <div className="admin-login-notice">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#C9A227" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
              <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
              <path d="M7 11V7a5 5 0 0 1 10 0v4" />
            </svg>
            <span>
              Restricted administrator access. All sign-in attempts and moderation actions are logged.
            </span>
          </div>
        </div>
      </div>
    </div>
  );
};
