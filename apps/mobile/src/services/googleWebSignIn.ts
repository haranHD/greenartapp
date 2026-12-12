const transactionKey = 'greenart_google_sign_in';
const transactionLifetimeMs = 10 * 60_000;

type GoogleSignInResult = { idToken: string } | { error: string };

export function googleAuthorizationUrl(clientId: string, redirectUri: string, state: string, nonce: string) {
  const url = new URL('https://accounts.google.com/o/oauth2/v2/auth');
  url.search = new URLSearchParams({
    client_id: clientId,
    redirect_uri: redirectUri,
    response_type: 'id_token',
    scope: 'openid email profile',
    state,
    nonce,
    prompt: 'select_account',
  }).toString();
  return url.href;
}

export function matchesGoogleNonce(idToken: string, nonce: string): boolean {
  const parts = idToken.split('.');
  if (parts.length !== 3 || !parts[1]) return false;
  try {
    const payload = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    return JSON.parse(atob(payload))?.nonce === nonce;
  } catch {
    return false;
  }
}

export function startGoogleWebSignIn(browser: Window, clientId: string, state: string, nonce: string): void {
  try {
    browser.sessionStorage.setItem(transactionKey, JSON.stringify({ state, nonce, startedAt: Date.now() }));
  } catch {
    throw new Error('Google sign-in needs site data enabled in this browser.');
  }
  browser.location.assign(googleAuthorizationUrl(clientId, browser.location.origin, state, nonce));
}

export function finishGoogleWebSignIn(browser: Window): GoogleSignInResult | null {
  const { hash, pathname, search } = browser.location;
  const params = new URLSearchParams(hash.slice(1));
  if (!params.has('id_token') && !(params.has('error') && params.has('state'))) return null;

  // Remove credentials from the URL before making any API requests.
  browser.history.replaceState(browser.history.state, '', pathname + search);
  const failure = { error: 'Google sign-in could not be confirmed. Please try again.' };

  try {
    const saved = browser.sessionStorage.getItem(transactionKey);
    browser.sessionStorage.removeItem(transactionKey);
    if (!saved) return failure;

    const { state, nonce, startedAt } = JSON.parse(saved);
    const elapsed = Date.now() - startedAt;
    if (typeof state !== 'string' || !state || params.get('state') !== state ||
      typeof nonce !== 'string' || !nonce || !Number.isFinite(elapsed) || elapsed < 0 || elapsed > transactionLifetimeMs) {
      return failure;
    }

    if (params.has('error')) {
      return params.get('error') === 'access_denied' ? { error: 'Google sign-in was cancelled.' } : failure;
    }

    const idToken = params.get('id_token');
    // The API verifies the token with Google before creating a session.
    return idToken && matchesGoogleNonce(idToken, nonce) ? { idToken } : failure;
  } catch {
    return failure;
  }
}
