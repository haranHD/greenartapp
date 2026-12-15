export type Permissions = { dailyLimit: number; extraSearches: boolean; brokerCard: boolean };
export type AccountMembership = {
  member: { userId: string; tier: 'Free'|'Premium'; status: string; premium: boolean; activatedAt: string; expiresAt?: string; source: string; searches: number };
  features: Permissions;
  plans: { free: Permissions; premium: Permissions };
  history: { action: string; source: string; recordedAt: string }[];
};

export function activePremium(data?: AccountMembership, now = Date.now()) {
  const m = data?.member;
  return !!m?.premium && m.tier === "Premium" && m.status === 'Active' && (!m.expiresAt || Date.parse(m.expiresAt) > now);
}

export function allowed(data: AccountMembership | undefined, feature: 'extraSearches'|'brokerCard', now = Date.now()) {
  return activePremium(data, now) && data?.features[feature] === true;
}
