import { sellerDismissal } from '../services/sellerDismissal';
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { SellerStatus, SellerStatusDto } from '@greenart/shared-types';
import { sellerNotice } from '../utils/sellerNotice';

function review(status: SellerStatus, applicantFeedback?: string, version = 2): SellerStatusDto {
  return { status, application: {
    id: 'example', version, status, applicantFeedback, reviewNotes: 'private',
  } } as unknown as SellerStatusDto;
}

test('approval and rejection notices use the review version and only show public feedback', () => {
  const approved = sellerNotice(review(SellerStatus.Approved, undefined, 4));
  const rejected = sellerNotice(review(SellerStatus.Rejected, '  Missing ownership proof  '));
  assert.match(approved!.title, /approved/);
  assert.match(rejected!.title, /rejected/);
  assert.equal(rejected!.message, 'Reason: Missing ownership proof');
  assert.notEqual(approved!.id, rejected!.id);
  assert.doesNotMatch(JSON.stringify([approved, rejected]), /private/);
  assert.equal(sellerNotice(review(SellerStatus.NeedsInformation, 'Update address'))?.message, 'Update address');
});

test('pending, suspended and absent applications do not display decisions', () => {
  assert.equal(sellerNotice(), null);
  assert.equal(sellerNotice(review(SellerStatus.PendingReview)), null);
  assert.equal(sellerNotice({ ...review(SellerStatus.Approved), status: SellerStatus.Suspended }), null);
});

test('Got it survives reopening and only dismisses that user and review', () => {
  const saved = new Map<string, string>();
  const localStorage = {
    getItem: (key: string) => saved.get(key),
    setItem: (key: string, value: string) => saved.set(key, value),
  };
  Object.assign(globalThis, { window: { localStorage } });
  try {
    assert.equal(sellerDismissal('a', 'review-1').isDismissed(), false);
    sellerDismissal('a', 'review-1').dismiss();
    assert.equal(sellerDismissal('a', 'review-1').isDismissed(), true);
    assert.equal(sellerDismissal('b', 'review-1').isDismissed(), false);
    assert.equal(sellerDismissal('a', 'review-2').isDismissed(), false);
  } finally {
    Reflect.deleteProperty(globalThis, 'window');
  }
});
