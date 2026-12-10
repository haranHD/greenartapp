import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mobileApi } from '../services/api';

const email = 'recovery@example.test';

test('password recovery preserves server expiry and resend delays, including zero', async ({ mock }) => {
  const data = { expiresIn: 300, resendAfter: 60 };
  mock.method(globalThis, 'fetch', async () => Response.json(data));

  assert.deepEqual(await mobileApi.requestPasswordRecovery(email), { expiresIn: 300, resendAfter: 60 });
  data.expiresIn = 0;
  data.resendAfter = 0;
  assert.deepEqual(await mobileApi.requestPasswordRecovery(email), { expiresIn: 0, resendAfter: 0 });
});

test('missing or invalid recovery timing does not report that the code has expired', async ({ mock }) => {
  const fetch = mock.method(globalThis, 'fetch', async () => Response.json({ message: 'Verification code requested.' }));

  assert.deepEqual(await mobileApi.requestPasswordRecovery(email), { expiresIn: undefined, resendAfter: undefined });
  fetch.mock.mockImplementation(async () => Response.json({ expiresIn: 'unknown', resendAfter: -1 }));
  assert.deepEqual(await mobileApi.requestPasswordRecovery(email), { expiresIn: undefined, resendAfter: undefined });
});

test('invalid recovery responses display a request error before opening code entry', async ({ mock }) => {
  mock.method(globalThis, 'fetch', async () => new Response('<html></html>'));

  await assert.rejects(mobileApi.requestPasswordRecovery(email), /Could not confirm the code request/);
});
