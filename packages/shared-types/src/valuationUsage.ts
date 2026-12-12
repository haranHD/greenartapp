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
  premiumAdditionalAllowance?: number;
  premiumExpiresAt?: string | null;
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

export interface PremiumSubscription {
  product: string;
  state: string;
  startsAt?: string | null;
  expiresAt?: string | null;
  autoRenews: boolean;
  updatedAt: string;
}

export interface PremiumMembership {
  usage: DailyValuationUsage;
  premiumEnabled: boolean;
  brokerCardsEnabled: boolean;
  premiumAdditionalAllowance: number;
  checkoutProduct?: string | null;
  storeProduct: string;
  canRestore: boolean;
  history: PremiumSubscription[];
}

export interface BrokerCard {
  brokerId: string;
  brokerName: string;
  businessName: string;
  operatingLocation: string;
  businessDescription?: string | null;
  publicPhone?: string | null;
  photoUrl?: string | null;
  suspended: boolean;
  active: boolean;
  expiresAt?: string | null;
  publicUrl?: string | null;
}

export interface BrokerCardInput {
  brokerName: string;
  businessName: string;
  operatingLocation: string;
  businessDescription?: string;
  phone?: string;
  sharePhone: boolean;
  photoUrl?: string;
}

export interface PremiumPaymentRecord {
  orderReference: string;
  product: string;
  state: string;
  amountMinor?: number | null;
  currency?: string | null;
  updatedAt: string;
}
