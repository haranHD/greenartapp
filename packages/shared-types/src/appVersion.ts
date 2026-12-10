export type AppPlatform = 'android' | 'ios';
export type AppUpdateMode = 'optional' | 'mandatory';

export interface AppVersionPolicy {
  platform: AppPlatform;
  latestVersion: string;
  latestBuild: string;
  minimumBuild: string;
  title: string;
  description: string;
  releaseNotes: string;
  mode: AppUpdateMode;
  storeUrl: string;
  enabled: boolean;
  effectiveAt: string;
  updatedAt: string;
  revision: number;
}

export type AppVersionPolicyInput = Omit<AppVersionPolicy, 'platform' | 'updatedAt'> & { releaseAvailable: boolean };
