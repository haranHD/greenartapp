import assert from 'node:assert/strict';
import test from 'node:test';
import { linkDestination, uploadType } from '../services/nativeCompatibility';
import { checkoutEnabled, membershipStore, type AccountMembership } from '../services/membership';
import { mobileApi } from '../services/api';

test('links accept only known destinations without auth parameters', () => {
  for (const target of ['home', 'profile', 'membership']) {
    assert.equal(linkDestination('group.greenart.mobile://' + target), target);
  }
  for (const value of ['https://example.org/profile', 'group.greenart.mobile://membership?token=x', 'group.greenart.mobile://admin']) {
    assert.equal(linkDestination(value), null);
  }
});

test('file provider fallback accepts supported types only', () => {
  assert.equal(uploadType('scan.PDF', 'application/octet-stream', true), 'application/pdf');
  assert.equal(uploadType('scan.pdf'), null);
  assert.equal(uploadType('photo.JPG'), 'image/jpeg');
  assert.equal(uploadType('photo.png', 'image/heic'), null);
  assert.equal(uploadType('file.unknown'), null);
});

test('membership maps store proof by platform without enabling payments', () => {
  const data = { plans: { stores: [
    {provider:'ios', proof:'signedTransaction', checkoutAvailable:false},
    {provider:'android', proof:'purchaseToken', checkoutAvailable:false},
  ] } } as AccountMembership;
  assert.equal(membershipStore(data,'android')?.proof,'purchaseToken');
  assert.equal(membershipStore(data,'ios')?.proof,'signedTransaction');
  assert.equal(membershipStore(data,'web'),undefined);
  assert.equal(checkoutEnabled,false);
});

test('Apple uses its own challenge and login routes', async () => {
  const paths: string[] = [];
  globalThis.fetch = async url => {
    paths.push(new URL(String(url)).pathname);
    return new Response(JSON.stringify({ nonce: 'test' }), { headers: { 'Content-Type': 'application/json' } });
  };
  assert.equal(await mobileApi.appleChallenge(), 'test');
  await mobileApi.loginWithIdentity('fixture', 'apple');
  assert.ok(paths[0].endsWith('/auth/apple/challenge'));
  assert.ok(paths[1].endsWith('/auth/apple'));
});

import { readSession, writeSession } from '../services/sessionKey.native';

test('mock native secure storage rotates and clears the refresh token', async () => {
  assert.equal(await readSession(), null);
  await writeSession('first');
  assert.equal(await readSession(), 'first');
  await writeSession('second');
  assert.equal(await readSession(), 'second');
  await writeSession(null);
  assert.equal(await readSession(), null);
});
