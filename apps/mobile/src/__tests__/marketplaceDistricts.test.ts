import assert from 'node:assert/strict';
import test from 'node:test';
import { districtName, districts, searchDistricts } from '../utils/marketplaceDistricts';

test('district picker includes all 38 unique districts without any listings', () => {
  assert.equal(new Set(districts).size, 38);
  assert.deepEqual(searchDistricts(''), ['All', ...districts]);
  assert.deepEqual(searchDistricts(' virudhu '), ['Virudhunagar']);
  assert.deepEqual(searchDistricts('unknown'), []);
});

test('legacy listings and alternate spellings resolve to official district names', () => {
  assert.equal(districtName(' Bhavani '), 'Erode');
  assert.equal(districtName('TIRUPUR District'), 'Tiruppur');
  assert.deepEqual(searchDistricts('Trichy'), ['Tiruchirappalli']);
  assert.deepEqual(searchDistricts('bhavani'), ['Erode']);
  for (const name of districts) assert.equal(districtName(name.toUpperCase()), name);
});
