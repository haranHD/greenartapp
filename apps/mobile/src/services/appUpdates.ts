import type { AppPlatform, AppVersionPolicy } from '@greenart/shared-types';

export type UpdateDecision = 'current' | 'optional' | 'mandatory';

function parseBuild(platform: AppPlatform, raw: string): number[] | null {
  const value = raw.trim();
  if (!(platform === 'android' ? /^\d+$/ : /^\d+(?:\.\d+){0,2}$/).test(value)) return null;
  const parts = value.split('.').map(Number);
  if (parts[0] < 1 || parts.some(part => !Number.isSafeInteger(part) || part > 2_100_000_000)) return null;
  return [parts[0], parts[1] ?? 0, parts[2] ?? 0];
}

function compareBuilds(left: number[], right: number[]) {
  return left[0] - right[0] || left[1] - right[1] || left[2] - right[2];
}

export function isOfficialStoreUrl(platform: AppPlatform, value: string): boolean {
  return platform === 'android'
    ? value === 'https://play.google.com/store/apps/details?id=group.greenart.mobile'
    : /^https:\/\/apps\.apple\.com\/(?:[a-z]{2}\/)?app\/(?:[a-zA-Z0-9%_-]+\/)?id[1-9][0-9]*\/?$/.test(value);
}

export function readVersionPolicy(value: unknown, platform: AppPlatform): AppVersionPolicy | null {
  if (!value || typeof value !== 'object') return null;
  const row = value as AppVersionPolicy;
  if (row.platform !== platform || row.enabled !== true ||
      (row.mode !== 'optional' && row.mode !== 'mandatory') ||
      !Number.isSafeInteger(row.revision) || row.revision < 1 ||
      typeof row.title !== 'string' || !row.title.trim() ||
      typeof row.description !== 'string' || typeof row.releaseNotes !== 'string' ||
      typeof row.latestVersion !== 'string' || !/^\d+\.\d+\.\d+$/.test(row.latestVersion) ||
      typeof row.storeUrl !== 'string' || !isOfficialStoreUrl(platform, row.storeUrl) ||
      typeof row.latestBuild !== 'string' || typeof row.minimumBuild !== 'string') return null;
  const latest = parseBuild(platform, row.latestBuild);
  const minimum = parseBuild(platform, row.minimumBuild);
  return latest && minimum && compareBuilds(minimum, latest) <= 0 ? row : null;
}

export function decideUpdate(platform: AppPlatform, installedBuild: string, policy: AppVersionPolicy | null): UpdateDecision {
  if (!policy) return 'current';
  const installed = parseBuild(platform, installedBuild);
  const latest = parseBuild(platform, policy.latestBuild);
  const minimum = parseBuild(platform, policy.minimumBuild);
  if (!installed || !latest || !minimum) return 'current';
  if (policy.mode === 'mandatory' && compareBuilds(installed, minimum) < 0) return 'mandatory';
  return compareBuilds(installed, latest) < 0 ? 'optional' : 'current';
}
