import assert from 'node:assert/strict';
import test from 'node:test';
import { LandUsageType } from '@greenart/shared-types';
import { mobileApi } from '../services/api';

test('legacy listing responses are safe for the workspace, cards and detail gallery', async () => {
  const originalFetch = globalThis.fetch;
  mobileApi.setBaseUrl('https://api.greenart.mock/api/v1');
  const listing = {
    id: 'listing-1', status: 'PendingReview',
    latitude: 11.45, longitude: 77.68,
    createdAtUtc: '2026-11-21T06:00:00Z', updatedAtUtc: '2026-11-21T06:01:00Z',
  };
  globalThis.fetch = async (_url, options) => Response.json(
    options?.method === 'POST' ? listing : [{ ...listing, images: null, documentsAvailable: null }]
  );
  try {
    const submitted = await mobileApi.createMarketplaceListing({
      title: 'Test plot', description: '', locality: 'Bhavani', district: 'Erode', state: 'Tamil Nadu',
      latitude: listing.latitude, longitude: listing.longitude, landUsage: LandUsageType.Residential,
      extentCent: 1, askingPriceTotal: 500000,
    }, 'test.token');
    const [owned] = await mobileApi.getMyMarketplaceListings('test.token');
    const [publicListing] = await mobileApi.getMarketplaceListings();
    for (const result of [submitted, owned, publicListing]) {
      assert.equal(result.id, listing.id);
      assert.equal(result.images.length, 0);
      assert.equal(result.documentsAvailable.length, 0);
      assert.deepEqual(result.coordinates, { latitude: 11.45, longitude: 77.68 });
      assert.equal(result.createdAt, listing.createdAtUtc);
      assert.equal(result.updatedAt, listing.updatedAtUtc);
    }
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test('uploadPropertyMedia enforces 10 MB limit and sends multipart FormData without manual boundary', async () => {
  const originalFetch = globalThis.fetch;
  mobileApi.setBaseUrl('https://api.greenart.mock/api/v1');

  try {
    // 1. Rejects > 10 MB client-side before hitting network
    await assert.rejects(
      mobileApi.uploadPropertyMedia(
        'prop-1',
        { uri: 'file:///tmp/huge.jpg', name: 'huge.jpg', mimeType: 'image/jpeg', size: 11 * 1024 * 1024 },
        'Photo',
        true,
        'test.token'
      ),
      /10 MB/
    );

    // 2. Sends multipart FormData with Authorization header and no manual Content-Type boundary
    let capturedHeaders: Headers | null = null;
    let capturedBody: any = null;
    globalThis.fetch = async (input, init) => {
      assert.ok(String(input).endsWith('/properties/prop-1/media'));
      assert.equal(init?.method, 'POST');
      capturedHeaders = new Headers(init?.headers);
      capturedBody = init?.body;
      return Response.json({
        id: 'media-1',
        kind: 'Photo',
        contentType: 'image/jpeg',
        isCover: true,
        sortOrder: 0,
        url: '/api/v1/properties/prop-1/media/media-1',
      }, { status: 201 });
    };

    const blob = new Blob([new Uint8Array([0xff, 0xd8, 0xff])], { type: 'image/jpeg' });
    const result = await mobileApi.uploadPropertyMedia(
      'prop-1',
      { uri: 'blob:test', name: 'plot.jpg', mimeType: 'image/jpeg', size: 3, webFile: blob },
      'Photo',
      true,
      'test.token'
    );

    assert.equal(result.id, 'media-1');
    assert.equal(result.isCover, true);
    assert.equal(capturedHeaders!.get('Authorization'), 'Bearer test.token');
    assert.equal(capturedHeaders!.has('Content-Type'), false);
    assert.ok(capturedBody instanceof FormData);
    assert.equal(capturedBody.get('kind'), 'Photo');
    assert.equal(capturedBody.get('isCover'), 'true');
  } finally {
    globalThis.fetch = originalFetch;
  }
});
