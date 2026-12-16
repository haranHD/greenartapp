import assert from 'node:assert/strict';
import { test } from 'node:test';
import { connection, safeApiFailure } from '../services/apiErrors';

test('mobile API errors withhold provider errors, configuration and credential values', () => {
  const providerError = { error: 'Invalid fixture-key at http://internal.test', code: 'provider-secret' };
  assert.deepEqual(safeApiFailure(503, providerError, '/localities/search'), {
    code: undefined, error: 'The service is temporarily unavailable. Please try again shortly.',
  });
  assert.equal(safeApiFailure(503, { ...providerError, code: 'geocoding_unconfigured' }, '/localities/search').error,
    'This feature is temporarily unavailable. Please try again later.');
});

test('session errors, daily allowance, throttling and bad credentials remain distinct', () => {
  assert.match(safeApiFailure(401, null, '/me').error, /session expired/);
  assert.match(safeApiFailure(401, null, '/auth/login').error, /Invalid email/);
  assert.match(safeApiFailure(429, null, '/estimates/area-market').error, /Too many requests/);
  assert.equal(safeApiFailure(429, { code: 'DailyValuationLimit' }, '/estimates/area-market').code, 'DailyValuationLimit');
});

test('registration shows the existing-account response', () => {
  const error = 'An account with this email already exists. Please sign in instead.';
  assert.equal(safeApiFailure(409, { error }, '/auth/register/request-otp').error, error);
});

test('Google sign-in shows the account verification and account status instructions', () => {
  const googlePath = 'https://greenart.example/api/v1/auth/google';
  const unverified = {
    error: 'An unverified account with this email already exists. Complete email verification before linking Google sign-in.',
  };
  assert.match(safeApiFailure(403, unverified, googlePath).error, /Open Create account and finish verifying your email/);
  assert.match(safeApiFailure(403, { error: 'Your account is Suspended. Please contact support.' }, googlePath).error, /account is suspended/);
  assert.match(safeApiFailure(403, { error: 'Your account is Deactivated. Please contact support.' }, googlePath).error, /account is deactivated/);
  assert.equal(safeApiFailure(401, null, googlePath).error, 'Google sign-in could not be verified. Please try again.');
  assert.equal(safeApiFailure(403, unverified, '/me').error, 'You don’t have access to this action.');
  assert.equal(safeApiFailure(403, { error: 'Internal provider details' }, googlePath).error, 'You don’t have access to this action.');
});

test('network recovery publishes one recovery event after service access returns', () => {
  let recovered = 0;
  const unsubscribe = connection.onRecovered(() => recovered++);
  try {
    connection.setOffline(true);
    connection.publish('service');
    assert.equal(connection.issue(), 'offline');
    connection.setOffline(false);
    assert.equal(connection.issue(), 'service');
    connection.publish(null);
    connection.publish(null);
    assert.equal(recovered, 1);
  } finally {
    connection.setOffline(false);
    connection.publish(null);
    unsubscribe();
  }
});

test('password login gives verification and account guidance only for recognized denials', () => {
  const login = '/api/v1/auth/login';
  const unverified = { error: 'Please verify your email address before signing in.' };
  assert.match(safeApiFailure(403, unverified, login).error, /verification code/);
  assert.match(safeApiFailure(403, { error: 'Your account is Suspended. Please contact support.' }, login).error, /suspended/);
  assert.match(safeApiFailure(403, { error: 'Your account is Deactivated. Please contact support.' }, login).error, /deactivated/);
  assert.doesNotMatch(safeApiFailure(403, unverified, '/me').error, /verification code/);
});

test('pricing failures distinguish storage, allowance and provider errors without exposing details', () => {
  const path = '/estimates/area-market';
  const body = { error: 'private provider details', code: 'ModelUnavailable' };
  assert.match(safeApiFailure(502, body, path).error, /pricing model/);
  assert.equal(safeApiFailure(502, body, '/auth/login').code, undefined);
  assert.match(safeApiFailure(503, {code: 'ValuationCacheUnavailable'}, path).error, /saved land prices/);
  assert.match(safeApiFailure(503, {code: 'ValuationUsageUnavailable'}, path).error, /allowance/);
  assert.doesNotMatch(safeApiFailure(502, body, path).error, /private provider/);
});
