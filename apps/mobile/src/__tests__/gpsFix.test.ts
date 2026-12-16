import assert from 'node:assert/strict';
import test from 'node:test';
import { collectGpsFix } from '../services/gpsFix';

const reading = (accuracy: number | null, latitude = 11.12345678, age = 0) => ({
  coords: { latitude, longitude: 77.98765432, accuracy },
  timestamp: Date.now() - age,
});

test('GPS keeps the most accurate fresh reading and ignores worse and stale readings', async () => {
  let removed = 0;
  const result = await collectGpsFix(async sample => {
    sample(reading(1, 11.2, 60000));
    sample(reading(1, NaN));
    sample(reading(64, 11.1));
    sample(reading(7.2));
    sample(reading(null, 11.3));
    sample(reading(18, 11.4));
    return { remove: () => { removed++; } };
  });
  assert.ok(result.success);
  assert.equal(result.location.latitude, 11.12345678);
  assert.equal(result.location.longitude, 77.98765432);
  assert.equal(result.location.accuracy, 7.2);
  assert.equal(removed, 1);
});

test('GPS releases a late subscription even when a precise reading arrives immediately', async () => {
  let removed = 0;
  const result = await collectGpsFix(async sample => {
    sample(reading(3));
    return { remove: () => { removed++; } };
  });
  await Promise.resolve();
  assert.ok(result.success);
  assert.equal(result.location.accuracy, 3);
  assert.equal(removed, 1);
});

test('a manual pin cancels a pending fix and discards intermediate readings', async () => {
  const controller = new AbortController();
  let removed = 0;
  const pending = collectGpsFix(async sample => {
    sample(reading(45));
    return { remove: () => { removed++; } };
  }, controller.signal);
  controller.abort();
  assert.equal((await pending).success, false);
  assert.equal(removed, 1);
});

test('a denied or failed watch cannot substitute an old location', async () => {
  for (const denied of [true, false]) {
    const result = await collectGpsFix(async (sample, fail) => {
      sample(reading(1, 11, 30000));
      fail(denied);
      return { remove() {} };
    });
    assert.equal(result.status, denied ? 'denied' : 'unavailable');
    assert.equal(result.success, false);
  }
});
