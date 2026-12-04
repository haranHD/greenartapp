export type StatusTone = 'green' | 'gold' | 'blue' | 'purple' | 'orange' | 'gray' | 'danger';

const SELLER_TYPE_BY_CODE: Record<number, string> = {
  0: 'Individual Owner',
  1: 'Promoter',
  2: 'Licensed Agent',
};

const SELLER_TYPE_BY_KEY: Record<string, string> = {
  IndividualOwner: 'Individual Owner',
  Promoter: 'Promoter',
  LicensedAgent: 'Licensed Agent',
};

const SELLER_STATUS_BY_CODE: Record<number, string> = {
  0: 'NotApplied',
  1: 'PendingReview',
  2: 'NeedsInformation',
  3: 'Approved',
  4: 'Rejected',
  5: 'Suspended',
};

const LISTING_STATUS_BY_CODE: Record<number, string> = {
  0: 'Draft',
  1: 'PendingReview',
  2: 'Active',
  3: 'Rejected',
  4: 'Sold',
  5: 'Archived',
  6: 'NeedsChanges',
  7: 'Suspended',
};

const ENQUIRY_STATUS_BY_CODE: Record<number, string> = {
  1: 'Submitted',
  2: 'Contacted',
  3: 'Closed',
  4: 'Spam',
};

const HUMAN_STATUS_LABELS: Record<string, string> = {
  NotApplied: 'Not Applied',
  PendingReview: 'Pending Review',
  NeedsInformation: 'Needs Info',
  NeedsChanges: 'Needs Changes',
  Approved: 'Approved',
  Active: 'Active',
  Rejected: 'Rejected',
  Suspended: 'Suspended',
  Sold: 'Sold',
  Draft: 'Draft',
  Archived: 'Archived',
  Submitted: 'Submitted',
  Contacted: 'Contacted',
  Closed: 'Closed',
  Spam: 'Spam',
};

export function formatSellerType(value: string | number | null | undefined): string {
  if (typeof value === 'number') {
    return SELLER_TYPE_BY_CODE[value] ?? `Type ${value}`;
  }
  if (typeof value === 'string') {
    const num = Number(value);
    if (value.trim() !== '' && Number.isFinite(num) && SELLER_TYPE_BY_CODE[num]) {
      return SELLER_TYPE_BY_CODE[num];
    }
    return SELLER_TYPE_BY_KEY[value] ?? value;
  }
  return 'Unknown';
}

export function normalizeSellerStatus(value: string | number | null | undefined): string {
  if (typeof value === 'number') {
    return SELLER_STATUS_BY_CODE[value] ?? String(value);
  }
  if (typeof value === 'string') {
    const num = Number(value);
    if (value.trim() !== '' && Number.isFinite(num) && SELLER_STATUS_BY_CODE[num]) {
      return SELLER_STATUS_BY_CODE[num];
    }
    return value;
  }
  return 'Unknown';
}

export function normalizeListingStatus(value: string | number | null | undefined): string {
  if (typeof value === 'number') {
    return LISTING_STATUS_BY_CODE[value] ?? String(value);
  }
  if (typeof value === 'string') {
    const num = Number(value);
    if (value.trim() !== '' && Number.isFinite(num) && LISTING_STATUS_BY_CODE[num]) {
      return LISTING_STATUS_BY_CODE[num];
    }
    return value;
  }
  return 'Unknown';
}

export function normalizeEnquiryStatus(value: string | number | null | undefined): string {
  if (typeof value === 'number') {
    return ENQUIRY_STATUS_BY_CODE[value] ?? String(value);
  }
  if (typeof value === 'string') {
    const num = Number(value);
    if (value.trim() !== '' && Number.isFinite(num) && ENQUIRY_STATUS_BY_CODE[num]) {
      return ENQUIRY_STATUS_BY_CODE[num];
    }
    return value;
  }
  return 'Unknown';
}

export function formatStatusLabel(normalizedStatus: string): string {
  return HUMAN_STATUS_LABELS[normalizedStatus] ?? normalizedStatus;
}

export function getStatusBadgeClass(normalizedStatus: string): string {
  switch (normalizedStatus) {
    case 'Approved':
    case 'Active':
    case 'Closed':
      return 'badge badge-green';
    case 'PendingReview':
    case 'Submitted':
      return 'badge badge-gold';
    case 'NeedsInformation':
    case 'NeedsChanges':
    case 'Contacted':
      return 'badge badge-blue';
    case 'Sold':
      return 'badge badge-purple';
    case 'Rejected':
    case 'Suspended':
    case 'Spam':
      return 'badge badge-danger';
    default:
      return 'badge badge-gray';
  }
}
