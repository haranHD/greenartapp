export type ApiFailure = 'offline' | 'timeout' | 'unreachable' | 'interrupted' | 'session' | 'configuration' | 'rateLimit' | 'unexpected';

export const failureMessages: Record<ApiFailure, string> = {
  offline: 'Please check your internet connection and try again.',
  timeout: 'This request took too long. Please try again.',
  unreachable: 'We’re having trouble connecting. Please try again shortly.',
  interrupted: 'The service is temporarily unavailable. Please try again shortly.',
  session: 'Your session expired. Sign in again to continue.',
  configuration: 'This feature is temporarily unavailable. Please try again later.',
  rateLimit: 'Too many requests. Wait a moment and try again.',
  unexpected: 'Something went wrong. Please try again.',
};

export class MobileApiError extends Error {
  constructor(public readonly kind: ApiFailure, message = failureMessages[kind]) {
    super(message);
    this.name = 'MobileApiError';
  }
}

const messagesByCode: Record<string, string> = {
  DailyValuationLimit: 'Daily free limit reached.',
  ValuationRequestPending: 'Your check is still in progress. Please wait.',
  ValuationAlreadyDelivered: 'This check has already been completed. Open it from your recent results.',
  ValuationRequestConflict: 'Start a new check for the selected location.',
  ValuationRequestExpired: 'This check expired. You can try again.',
  ValuationRequestIdRequired: 'Update the app to continue checking land prices.',
  ValuationUsageUnavailable: 'We couldn’t check your valuation allowance. Please retry.',
  ValuationRetryPending: 'Market research is temporarily unavailable. Please try again shortly.',
  ValuationCacheUnavailable: 'We couldn’t load saved land prices. Please retry this pin.',
  geocoding_upstream_error: 'Place suggestions are unavailable. Select a saved location or move the map pin.',
  geocoding_timeout: 'Location search timed out. Try again or move the map pin.',
  geocoding_error: 'Location search failed. Try again or move the map pin.',
  DuplicateRequestInFlight: 'A price check is already in progress for this location.',
  UpstreamServerError: failureMessages.interrupted,
  ValuationFailed: 'The valuation could not be completed. Please retry this pin.',
  InvalidOrIncompleteResponse: 'The market data could not be verified. Please retry this pin.',
  WebSearchToolFailure: 'Market research could not be retrieved. Please retry this pin.',
  geocoding_unconfigured: failureMessages.configuration,
  geocoding_denied: failureMessages.configuration,
  geocoding_permissiondenied: failureMessages.configuration,
  geocoding_invalidresponse: failureMessages.interrupted,
  CheckoutUnavailable: 'Checkout is unavailable or already in progress. Check your payment status before trying again.',
  CheckoutDisabled: 'Premium purchases are currently unavailable.',
  PurchaseUnverified: 'This purchase could not be verified.',
  PurchaseCheckUnavailable: 'Store verification is temporarily unavailable. Check payment status again shortly.',
};

const pricingErrors: Record<string, string> = {
  ResearchNotConfigured: 'Market research is not configured. Please contact support.',
  ModelUnavailable: 'The pricing model is unavailable. Please contact support.',
  AuthenticationFailure: 'The pricing provider could not be reached. Please contact support.',
  RateLimitExceeded: 'Market research is busy. Please wait a minute and retry.',
  QuotaExhausted: 'Market research has reached its limit. Please try again later.',
};

const knownValidationMessages = new Set([
  'Daily allowance reached',
  'Target coordinates are outside supported India regions.',
  'Invalid email/username or password.',
  'An account with this email already exists. Please sign in instead.',
  'Current password is incorrect.',
  'This account uses Google sign-in.',
  'Use your existing sign-in method for this email.',
  'Choose a password different from your current password.',
  'Enter matching new passwords of at least eight characters.',
  'The code is incorrect or expired. Request a new code if needed.',
  'Password recovery has expired. Request a new code.',
  'Confirm your identity to delete the account.',
  'Invalid verification code.',
  'Verification code has expired. Please request a new one.',
  'No pending verification code found for this email.',
  'Add at least one property photo and one private verification document before submitting.',
  'Listing has changed. Reload and try again.',
]);

export const verifyBeforeLogin = 'Verify your email to sign in. Complete your details below to request a verification code.';

const googleSignInDenials = new Map([
  ['An unverified account with this email already exists. Complete email verification before linking Google sign-in.',
    'An account with this email is waiting for verification. Open Create account and finish verifying your email, then try Google sign-in again.'],
  ['Your account is Suspended. Please contact support.',
    'Your account is suspended. Please contact support.'],
  ['Your account is Deactivated. Please contact support.',
    'Your account is deactivated. Please contact support.'],
]);

export function safeApiFailure(status: number, body: unknown, path: string) {
  const record = body && typeof body === 'object' ? body as Record<string, unknown> : {};
  const rawCode = typeof record.code === 'string' ? record.code : '';
  const code = Object.prototype.hasOwnProperty.call(messagesByCode, rawCode) ? rawCode : undefined;
  if (path.endsWith('/estimates/area-market') && Object.prototype.hasOwnProperty.call(pricingErrors, rawCode)) {
    return { code: rawCode, error: pricingErrors[rawCode] };
  }
  const rawMessage = typeof record.error === 'string' ? record.error : undefined;
  const kind: ApiFailure = status === 401 ? 'session' : status === 402 ? 'configuration' : status === 429 ? 'rateLimit' :
    status === 408 || status === 504 ? 'timeout' : status >= 500 ? 'interrupted' : 'unexpected';
  const generic = status === 400 ? 'Check the information you entered and try again.'
    : status === 403 ? 'You don’t have access to this action.'
    : status === 404 ? 'This item is no longer available.' : failureMessages[kind];
  const googleSignIn = path.endsWith('/auth/google');
  const appleSignIn = path.endsWith("/auth/apple");
  let error = generic;
  if (code) {
    error = messagesByCode[code];
  } else if (status < 500 && rawMessage && knownValidationMessages.has(rawMessage)) {
    error = rawMessage;
  } else if (status === 403 && path.endsWith('/auth/login') && rawMessage) {
    error = rawMessage === 'Please verify your email address before signing in.'
      ? verifyBeforeLogin : googleSignInDenials.get(rawMessage) ?? generic;
  } else if (status === 403 && (googleSignIn || appleSignIn) && rawMessage) {
    error = googleSignInDenials.get(rawMessage) ?? generic;
  } else if (status === 401 && appleSignIn) {
    error = "Apple sign-in could not be verified. Please try again.";
  } else if (status === 401 && googleSignIn) {
    error = 'Google sign-in could not be verified. Please try again.';
  } else if (status === 401 && path.endsWith('/auth/login')) {
    error = 'Invalid email/username or password.';
  }
  return { code, error };
}

export type ConnectionIssue = 'offline' | 'service' | null;
let offline = false;
let issue: ConnectionIssue = null;
const listeners = new Set<(issue: ConnectionIssue) => void>();
const recoveries = new Set<() => void>();

export const connection = {
  isOffline: () => offline,
  issue: () => issue,
  publish(next: ConnectionIssue) {
    const adjusted = offline ? 'offline' : next;
    if (adjusted === issue) return;
    const wasInterrupted = issue !== null;
    issue = adjusted;
    listeners.forEach(listener => listener(issue));
    if (wasInterrupted && issue === null) recoveries.forEach(recover => recover());
  },
  setOffline(value: boolean) {
    const changed = value !== offline;
    offline = value;
    if (changed) this.publish(value ? 'offline' : 'service');
  },
  subscribe(listener: (value: ConnectionIssue) => void) {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  },
  onRecovered(listener: () => void) {
    recoveries.add(listener);
    return () => { recoveries.delete(listener); };
  },
};
