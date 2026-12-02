import test from 'node:test';
import assert from 'node:assert/strict';
import {
  cleanLocationParts,
  computeRangeMarkerPercent,
  extractHostname,
  formatInrCompact,
  formatUnitRateCompact,
  getConfidenceStyle,
} from '../utils/valuationDisplay';

test('formatInrCompact formats Indian rupee ranges without overflow', () => {
  assert.equal(formatInrCompact(20000), '₹20,000');
  assert.equal(formatInrCompact(75000), '₹75,000');
  assert.equal(formatInrCompact(460000), '₹4.60 L');
  assert.equal(formatInrCompact(950000), '₹9.50 L');
  assert.equal(formatInrCompact(1500000), '₹15.00 L');
  assert.equal(formatInrCompact(95000000), '₹9.50 Cr');
  assert.equal(formatInrCompact(0), '—');
  assert.equal(formatInrCompact(null), '—');
});

test('formatUnitRateCompact formats per-sqft and per-acre values cleanly', () => {
  assert.equal(formatUnitRateCompact(803.49, 'SqFt'), '₹803');
  assert.equal(formatUnitRateCompact(29.43, 'SqFt'), '₹29.43');
  assert.equal(formatUnitRateCompact(35000000, 'Acre'), '₹3.50 Cr');
  assert.equal(formatUnitRateCompact(3500000, 'Acre'), '₹35.00 L');
});

test('computeRangeMarkerPercent calculates bounded marker positions safely', () => {
  assert.equal(computeRangeMarkerPercent(450000, 900000, 1500000), 42.9);
  assert.equal(computeRangeMarkerPercent(500000, 500000, 500000), 50);
  assert.equal(computeRangeMarkerPercent(100000, 100000, 500000), 4);
  assert.equal(computeRangeMarkerPercent(100000, 500000, 500000), 96);
  assert.equal(computeRangeMarkerPercent(null, 500000, 900000), 50);
});

test('cleanLocationParts strips invalid tokens and duplicates', () => {
  assert.equal(
    cleanLocationParts(['Bhavani', '[no name]', 'Erode', 'null', 'undefined', 'Tamil Nadu']),
    'Bhavani · Erode · Tamil Nadu'
  );
  assert.equal(
    cleanLocationParts(['Erode', 'Erode', 'Unknown', 'Tamil Nadu']),
    'Erode · Tamil Nadu'
  );
});

test('extractHostname extracts clean domain names for source rows', () => {
  assert.equal(extractHostname('https://www.99acres.com/residential-land-in-erode-ffid'), '99acres.com');
  assert.equal(extractHostname('https://1acre.in/lands-for-sale/erode-tamil-nadu'), '1acre.in');
  assert.equal(extractHostname('not-a-url'), null);
});

test('getConfidenceStyle maps High, Moderate, and Low confidence accessibly', () => {
  assert.equal(getConfidenceStyle('High')?.label, 'High confidence');
  assert.equal(getConfidenceStyle('Moderate')?.label, 'Moderate confidence');
  assert.equal(getConfidenceStyle('Low')?.label, 'Low confidence');
  assert.equal(getConfidenceStyle(null), null);
});
