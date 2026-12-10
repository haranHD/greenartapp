export interface DailyValuationUsage {
  freeAllowance: number;
  freeUsed: number;
  freeRemaining: number;
  paidAllowance: number;
  paidUsed: number;
  paidRemaining: number;
  resetAt: string;
  checkoutAvailable: boolean;
  premiumAllowance: number;
  androidProduct?: string;
  iosProduct?: string;
}

export interface DayPassTransaction {
  id: string;
  provider: 'android' | 'ios';
  product: string;
  reference: string;
  state: 'Pending' | 'Verified' | 'Failed' | 'Refunded' | 'Revoked';
  amountMinor?: number;
  currency?: string;
  allowance: number;
  purchasedAt: string;
  expiresAt: string;
}
