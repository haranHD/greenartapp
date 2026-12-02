export function formatInrCompact(val?: number | null): string {
  if (val === undefined || val === null || !Number.isFinite(val) || val <= 0) return '—';
  if (val >= 10_000_000) {
    return `₹${(val / 10_000_000).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} Cr`;
  }
  if (val >= 100_000) {
    return `₹${(val / 100_000).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} L`;
  }
  return `₹${Math.round(val).toLocaleString('en-IN')}`;
}

export function formatUnitRateCompact(val?: number | null, unit: 'Cent' | 'SqFt' | 'Acre' = 'Cent'): string {
  if (val === undefined || val === null || !Number.isFinite(val) || val <= 0) return '—';
  if (unit === 'SqFt' && val < 1000) {
    const digits = val < 100 ? 2 : 0;
    return `₹${val.toLocaleString('en-IN', { minimumFractionDigits: digits, maximumFractionDigits: digits })}`;
  }
  return formatInrCompact(val);
}

export function computeRangeMarkerPercent(
  low?: number | null,
  central?: number | null,
  high?: number | null
): number {
  if (
    low === undefined || low === null || !Number.isFinite(low) ||
    central === undefined || central === null || !Number.isFinite(central) ||
    high === undefined || high === null || !Number.isFinite(high)
  ) {
    return 50;
  }
  if (high <= low) {
    return 50;
  }
  const raw = ((central - low) / (high - low)) * 100;
  return Math.max(4, Math.min(96, Math.round(raw * 10) / 10));
}

const INVALID_LOCATION_TOKENS = new Set(['[no name]', 'null', 'undefined', 'unknown', 'n/a', 'na', '']);

export function cleanLocationParts(parts: Array<string | null | undefined>): string {
  const cleaned: string[] = [];
  for (const part of parts) {
    if (typeof part !== 'string') continue;
    const trimmed = part.trim();
    if (!trimmed) continue;
    if (INVALID_LOCATION_TOKENS.has(trimmed.toLowerCase())) continue;
    if (!cleaned.some((existing) => existing.toLowerCase() === trimmed.toLowerCase())) {
      cleaned.push(trimmed);
    }
  }
  return cleaned.join(' · ');
}

export function extractHostname(url?: string | null): string | null {
  if (!url || typeof url !== 'string') return null;
  try {
    const parsed = new URL(url.trim());
    return parsed.hostname.replace(/^www\./i, '') || null;
  } catch {
    return null;
  }
}

export interface ConfidenceStyle {
  label: string;
  textColor: string;
  bgColor: string;
  borderColor: string;
  dotColor: string;
}

export function getConfidenceStyle(confidence?: string | null): ConfidenceStyle | null {
  const normalized = (confidence ?? '').trim().toLowerCase();
  if (normalized === 'high') {
    return {
      label: 'High confidence',
      textColor: '#047857',
      bgColor: '#ECFDF5',
      borderColor: '#A7F3D0',
      dotColor: '#10B981',
    };
  }
  if (normalized === 'moderate' || normalized === 'medium') {
    return {
      label: 'Moderate confidence',
      textColor: '#B45309',
      bgColor: '#FFFBEB',
      borderColor: '#FDE68A',
      dotColor: '#F59E0B',
    };
  }
  if (normalized === 'low') {
    return {
      label: 'Low confidence',
      textColor: '#5B21B6',
      bgColor: '#F5F0FA',
      borderColor: '#DDD6FE',
      dotColor: '#7C3AED',
    };
  }
  return null;
}
