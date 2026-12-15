import { mobileApi } from '../services/api';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { gpsRequest, matchLabel, metadata, permissions, usable } from '../services/gpsPhoto';

const granted = async () => ({ granted: true });
const denied = async () => ({ granted: false });
test('camera and foreground location must both be granted', async () => {
  await assert.rejects(permissions(denied, granted), /camera/);
  await assert.rejects(permissions(granted, denied), /foreground/);
  await permissions(granted, granted);
});
test('capture freshness, accuracy, mock status and server mismatch', () => {
  const p = { timestamp: 1000, coords: { latitude: 11, longitude: 77, accuracy: 50, altitude: null, altitudeAccuracy: null, speed: null, heading: null } };
  const rules = { maximum: 50, preferred: 20, tolerance: 100, seconds: 15 };
  assert.ok(usable(p,rules,16000));
  assert.ok(!usable(p,rules,16001));
  assert.ok(!usable({...p,coords:{...p.coords,accuracy:51}},rules,1000));
  assert.equal(metadata('id',p,new Date()).mocked,null);
  const fix = metadata('id',{...p,mocked:true},new Date(2000));
  assert.equal(fix.mocked,true);
  assert.equal(fix.readingAt,new Date(1000).toISOString());
  assert.match(matchLabel({lines:[],distance:112.9,mismatch:true}),/mismatch · 113 m/);
});
test('interrupted upload reports progress and a retryable network error', async () => {
  const old = globalThis.XMLHttpRequest;
  let progress = 0;
  class Fake {
    upload = { onprogress: (_: unknown) => {} };
    onerror = () => {};
    open() {}
    setRequestHeader() {}
    send() { this.upload.onprogress({loaded: 4,total: 10}); this.onerror(); }
  }
  globalThis.XMLHttpRequest = Fake as any;
  try {
    await assert.rejects(gpsRequest('test','token',new FormData(), n => progress = n), /internet/);
    assert.equal(progress,40);
  } finally { globalThis.XMLHttpRequest = old; }
});

test('gallery files stay on the ordinary media route without GPS metadata', async () => {
  const original = globalThis.fetch;
  mobileApi.setBaseUrl('https://api.greenart.mock/api/v1');
  let destination = '';
  let form: FormData | undefined;
  globalThis.fetch = async (url, init) => {
    destination = String(url);
    form = init?.body as FormData;
    return Response.json({ id: 'media' });
  };
  try {
    await mobileApi.uploadPropertyMedia('plot', {
      uri: '', name: 'gallery.jpg', mimeType: 'image/jpeg', webFile: new Blob(['fixture']),
    }, 'Photo', false, 'test.token');
    assert.match(destination, /\/properties\/plot\/media$/);
    assert.equal(form?.get('kind'), 'Photo');
    assert.equal(form?.has('metadata'), false);
  } finally { globalThis.fetch = original; }
});
