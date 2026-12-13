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
