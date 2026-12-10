import { useEffect, useState } from 'react';
import type { AppPlatform, AppVersionPolicy, AppVersionPolicyInput } from '@greenart/shared-types';
import { api } from '../services/api';
import './operationalForms.css';

function dateInput(iso: string) {
  const date = new Date(iso);
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

function blankPolicy(platform: AppPlatform): AppVersionPolicyInput {
  return {
    latestVersion: '', latestBuild: '', minimumBuild: '', title: '', description: '', releaseNotes: '',
    mode: 'optional', storeUrl: platform === 'android' ? 'https://play.google.com/store/apps/details?id=group.greenart.mobile' : '',
    enabled: false, effectiveAt: dateInput(new Date().toISOString()), revision: 0, releaseAvailable: false,
  };
}

function editPolicy(row: AppVersionPolicy): AppVersionPolicyInput {
  return {
    latestVersion: row.latestVersion, latestBuild: row.latestBuild, minimumBuild: row.minimumBuild,
    title: row.title, description: row.description, releaseNotes: row.releaseNotes, mode: row.mode,
    storeUrl: row.storeUrl, enabled: row.enabled, effectiveAt: dateInput(row.effectiveAt),
    revision: row.revision, releaseAvailable: false,
  };
}

export function AppVersionManagementView() {
  const [platform, setPlatform] = useState<AppPlatform>('android');
  const [saved, setSaved] = useState<Partial<Record<AppPlatform, AppVersionPolicy>>>({});
  const [forms, setForms] = useState<Partial<Record<AppPlatform, AppVersionPolicyInput>>>({});
  const [loading, setLoading] = useState(true);
  const [loadFailed, setLoadFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setLoadFailed(false);
    setError('');
    void api.getAppVersionPolicies(controller.signal).then(items => {
      if (controller.signal.aborted) return;
      const policies = Object.fromEntries(items.map(item => [item.platform, item]));
      setSaved(policies);
      setForms({
        android: policies.android ? editPolicy(policies.android) : blankPolicy('android'),
        ios: policies.ios ? editPolicy(policies.ios) : blankPolicy('ios'),
      });
    }).catch(() => {
      if (!controller.signal.aborted) {
        setLoadFailed(true);
        setError('Could not load update policies. Confirm the API and database migration are available.');
      }
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [reload]);

  const draft = forms[platform];
  const current = saved[platform];
  const set = <Key extends keyof AppVersionPolicyInput>(key: Key, value: AppVersionPolicyInput[Key]) => {
    setForms(existing => {
      const form = existing[platform];
      return form ? { ...existing, [platform]: { ...form, [key]: value } } : existing;
    });
    setNotice('');
  };

  async function save(input: AppVersionPolicyInput, disabling = false) {
    setBusy(true);
    setNotice('');
    setError('');
    try {
      const date = new Date(input.effectiveAt);
      if (!Number.isFinite(date.getTime())) throw new Error('Enter a valid effective date and time.');
      const result = await api.saveAppVersionPolicy(platform, { ...input, effectiveAt: date.toISOString() });
      setSaved(previous => ({ ...previous, [platform]: result }));
      setForms(previous => ({ ...previous, [platform]: editPolicy(result) }));
      setNotice(disabling ? 'Announcement disabled. Apps will see the change on their next check.' : 'Update policy saved.');
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Could not save the policy.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="operations-view" aria-labelledby="app-version-title">
      <div className="workspace-intro">
        <h1 id="app-version-title">App Version Management</h1>
        <p className="workspace-description">Manage update announcements for releases available in Google Play or the App Store.</p>
      </div>
      <div className="operational-tabs" role="group" aria-label="Platform">
        {(['android', 'ios'] as const).map(value => (
          <button key={value} className={`btn ${platform === value ? 'btn-primary' : 'btn-secondary'}`}
            type="button" disabled={busy} aria-pressed={platform === value}
            onClick={() => { setPlatform(value); setNotice(''); if (!loadFailed) setError(''); }}>
            {value === 'android' ? 'Android' : 'iOS'}
          </button>
        ))}
      </div>
      {loading && <p role="status">Loading app version policies…</p>}
      {error && <div className="flash-banner flash-error" role="alert">
        <span>{error}</span><button type="button" className="btn btn-sm" disabled={busy} onClick={() => setReload(value => value + 1)}>Reload policies</button>
      </div>}
      {notice && <p role="status">{notice}</p>}
      {!loading && !loadFailed && draft && (
        <form className="operational-form" onSubmit={event => { event.preventDefault(); void save(draft); }}>
          <div className="operational-summary">
            <div>
              <strong>{!current ? 'No policy configured' : !current.enabled ? 'Announcement disabled'
                : Date.parse(current.effectiveAt) > Date.now() ? 'Announcement scheduled' : 'Announcement active'}</strong>
              {current && <p>Last updated {new Date(current.updatedAt).toLocaleString()}</p>}
            </div>
            {current?.enabled && <button type="button" className="btn btn-secondary" disabled={busy}
              onClick={() => void save({ ...editPolicy(current), effectiveAt: current.effectiveAt, enabled: false }, true)}>
              Disable announcement
            </button>}
          </div>
          <fieldset className="operational-fields" disabled={busy}>
            <legend>Release details</legend>
            <label>Latest released version<input className="text-input" required maxLength={24}
              placeholder="1.2.3" value={draft.latestVersion} onChange={e => set('latestVersion', e.target.value)} /></label>
            <label>Latest released build<input className="text-input" required maxLength={32}
              value={draft.latestBuild} onChange={e => set('latestBuild', e.target.value)} /></label>
            <label>Minimum supported build<input className="text-input" required maxLength={32}
              value={draft.minimumBuild} onChange={e => set('minimumBuild', e.target.value)} /></label>
            <label>Update policy<select className="text-input" value={draft.mode}
              onChange={e => set('mode', e.target.value === 'mandatory' ? 'mandatory' : 'optional')}>
              <option value="optional">Optional</option><option value="mandatory">Required below minimum build</option>
            </select></label>
            <label className="operational-full">Official store URL<input className="text-input" required type="url" maxLength={400}
              value={draft.storeUrl} onChange={e => set('storeUrl', e.target.value)} /></label>
            <label className="operational-full">Update title<input className="text-input" required maxLength={120}
              value={draft.title} onChange={e => set('title', e.target.value)} /></label>
            <label className="operational-full">Update description<textarea className="text-input" rows={3} maxLength={1000}
              value={draft.description} onChange={e => set('description', e.target.value)} /></label>
            <label className="operational-full">Release notes<textarea className="text-input" rows={4} maxLength={4000}
              value={draft.releaseNotes} onChange={e => set('releaseNotes', e.target.value)} /></label>
            <label>Effective date and time (local)<input className="text-input" required type="datetime-local"
              value={draft.effectiveAt} onChange={e => set('effectiveAt', e.target.value)} /></label>
            <label className="operational-checkbox operational-full">
              <input type="checkbox" checked={draft.enabled} onChange={e => set('enabled', e.target.checked)} /> Enable announcement
            </label>
            {draft.enabled && <label className="operational-checkbox operational-full">
              <input type="checkbox" required checked={draft.releaseAvailable} onChange={e => set('releaseAvailable', e.target.checked)} />
              I confirmed this build is available in the store to the intended users.
            </label>}
          </fieldset>
          <button type="submit" className="btn btn-primary" disabled={busy}>{busy ? 'Saving…' : 'Save policy'}</button>
        </form>
      )}
    </section>
  );
}
