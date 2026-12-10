import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AppVersionPolicy } from '@greenart/shared-types';
import { ListingStatus, listingStatusLabel, normalizeListingSaleStatus, normalizeListingStatus } from '@greenart/shared-types';
import { decideUpdate, isOfficialStoreUrl, readVersionPolicy } from '../services/appUpdates';

const android: AppVersionPolicy = {
  platform: 'android', latestVersion: '1.2.0', latestBuild: '120', minimumBuild: '110',
  title: 'GreenArt update', description: 'An update is available.', releaseNotes: '',
  mode: 'optional', storeUrl: 'https://play.google.com/store/apps/details?id=group.greenart.mobile',
  enabled: true, effectiveAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z', revision: 1,
};

test('Android compares installed build and separates optional and mandatory thresholds', () => {
  assert.equal(decideUpdate('android', '120', android), 'current');
  assert.equal(decideUpdate('android', '121', android), 'current');
  assert.equal(decideUpdate('android', '109', android), 'optional');
  const mandatory: AppVersionPolicy = { ...android, mode: 'mandatory' };
  assert.equal(decideUpdate('android', '110', mandatory), 'optional');
  assert.equal(decideUpdate('android', '109', mandatory), 'mandatory');
});

test('iOS compares each native build segment numerically', () => {
  const policy = readVersionPolicy({
    ...android, platform: 'ios', latestBuild: '3.11.2', minimumBuild: '3.10',
    storeUrl: 'https://apps.apple.com/in/app/greenart/id123456', mode: 'mandatory',
  }, 'ios');
  assert.ok(policy);
  assert.equal(decideUpdate('ios', '3.9.30', policy), 'mandatory');
  assert.equal(decideUpdate('ios', '3.10.0', policy), 'optional');
  assert.equal(decideUpdate('ios', '3.11.2', policy), 'current');
});

test('disabled, unavailable and malformed policies leave the application available', () => {
  for (const payload of [null, undefined, { ...android, enabled: false }, { ...android, revision: -1 },
    { ...android, minimumBuild: '140' }, { ...android, latestBuild: '1.2.0' }, { ...android, mode: 'other' }]) {
    assert.equal(readVersionPolicy(payload, 'android'), null);
  }
  assert.equal(decideUpdate('android', '99', null), 'current');
  assert.equal(decideUpdate('android', '', { ...android, mode: 'mandatory' }), 'current');
});

test('store links are restricted to the expected HTTPS listing URL', () => {
  assert.equal(isOfficialStoreUrl('android', android.storeUrl), true);
  assert.equal(isOfficialStoreUrl('android', android.storeUrl.replace('greenart.mobile', 'other.app')), false);
  assert.equal(isOfficialStoreUrl('android', android.storeUrl.replace('play.google.com', 'play.google.com.example.test')), false);
  assert.equal(isOfficialStoreUrl('ios', 'https://apps.apple.com/in/app/greenart/id123456'), true);
  assert.equal(isOfficialStoreUrl('ios', 'https://apps.apple.com/in/app/greenart/id123456?redirect=1'), false);
});

test('seller status labels distinguish corrections, suspended and unpublished listings', () => {
  assert.equal(normalizeListingStatus(6), ListingStatus.NeedsChanges);
  assert.equal(normalizeListingStatus('7'), ListingStatus.Suspended);
  assert.equal(normalizeListingStatus('Rejected'), ListingStatus.Rejected);
  assert.equal(listingStatusLabel(ListingStatus.Active, normalizeListingSaleStatus(2)), 'Unpublished');
  assert.equal(listingStatusLabel(ListingStatus.PendingReview), 'Pending review');
});
