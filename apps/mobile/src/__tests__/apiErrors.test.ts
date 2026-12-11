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
