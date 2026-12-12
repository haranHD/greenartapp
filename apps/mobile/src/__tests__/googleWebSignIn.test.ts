import test from 'node:test';
import assert from 'node:assert/strict';
import { finishGoogleWebSignIn, startGoogleWebSignIn } from '../services/googleWebSignIn';

function browserFixture() {
  const sessions = new Map<string, string>();
  let destination = '';
  const location = {
    origin: 'https://landzo.example', pathname: '/', search: '?campaign=example', hash: '',
    assign(url: string) { destination = url; },
  };
  const browser = {
    location,
    sessionStorage: {
      setItem(key: string, value: string) { sessions.set(key, value); },
      getItem(key: string) { return sessions.get(key) ?? null; },
      removeItem(key: string) { sessions.delete(key); },
    },
    history: {
      state: null,
      replaceState(_state: unknown, _title: string, url: string) {
        assert.equal(url, '/?campaign=example');
        location.hash = '';
      },
    },
  } as unknown as Window;
  startGoogleWebSignIn(browser, 'web-client', 'browser-state', 'request-nonce');
  return { browser, destination, sessions };
}

function identityToken(nonce: string) {
  const payload = Buffer.from(JSON.stringify({ nonce })).toString('base64url');
  return `eyJhbGciOiJSUzI1NiJ9.${payload}.test-signature`;
}

test('web sign-in navigates the current tab and consumes the ID token once', () => {
  const { browser, destination } = browserFixture();
  const url = new URL(destination);
  assert.equal(url.origin, 'https://accounts.google.com');
  assert.equal(url.searchParams.get('client_id'), 'web-client');
  assert.equal(url.searchParams.get('redirect_uri'), browser.location.origin);
  assert.equal(url.searchParams.get('response_type'), 'id_token');
  assert.equal(url.searchParams.get('state'), 'browser-state');
  assert.equal(url.searchParams.get('nonce'), 'request-nonce');

  const idToken = identityToken('request-nonce');
  const callback = `#state=browser-state&id_token=${idToken}`;
  browser.location.hash = callback;
  assert.deepEqual(finishGoogleWebSignIn(browser), { idToken });
  assert.equal(browser.location.hash, '');
  browser.location.hash = callback;
  assert.deepEqual(finishGoogleWebSignIn(browser), { error: 'Google sign-in could not be confirmed. Please try again.' });
});

test('web sign-in rejects unrelated and expired callbacks and reports cancellation', () => {
  const cases = [
    { state: 'different-state', nonce: 'request-nonce' },
    { state: 'browser-state', nonce: 'different-nonce' },
    { state: 'browser-state', nonce: 'request-nonce', expired: true },
  ];
  for (const { state, nonce, expired } of cases) {
    const { browser, sessions } = browserFixture();
    if (expired) {
      for (const [key, saved] of sessions) {
        sessions.set(key, JSON.stringify({ ...JSON.parse(saved), startedAt: Date.now() - 11 * 60_000 }));
      }
    }
    browser.location.hash = `#state=${state}&id_token=${identityToken(nonce)}`;
    assert.deepEqual(finishGoogleWebSignIn(browser), { error: 'Google sign-in could not be confirmed. Please try again.' });
    assert.equal(browser.location.hash, '');
    assert.equal(sessions.size, 0);
  }

  const { browser } = browserFixture();
  browser.location.hash = '#error=access_denied&state=browser-state';
  assert.deepEqual(finishGoogleWebSignIn(browser), { error: 'Google sign-in was cancelled.' });
});
