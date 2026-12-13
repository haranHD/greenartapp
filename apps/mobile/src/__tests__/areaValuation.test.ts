import assert from 'node:assert/strict';
import test from 'node:test';
import { AREA_CATEGORIES, mobileApi } from '../services/api';

const palani = { latitude: 10.45, longitude: 77.5161 };
const bhavani = { latitude: 11.4471, longitude: 77.684 };

const categories = AREA_CATEGORIES.map((category, index) => ({
  category, status: index === 0 ? 'Available' : index === 1 ? 'Queued' : 'Unavailable',
  central: index === 0 ? { perCent: 200000, perSqFt: 459.14, perAcre: 20000000 } : null,
  lastUpdatedUtc: new Date().toISOString(),
  expiresUtc: new Date(Date.now() + 86_400_000).toISOString(),
  sourceCategory: index === 0 ? 'AdvertisedAskingPrice' : null,
}));

test('area valuation sends confirmed coordinates with all categories and parses partial availability', async () => {
  const original = global.fetch;
  try {
    global.fetch = async (input, init) => {
      assert.ok(String(input).endsWith('/estimates/area-market'));
      assert.equal(init?.method, 'POST');
      assert.deepEqual(JSON.parse(String(init?.body)), { ...palani, includeIndustrial: true, acceptOlderResearch: true });
      assert.equal(new Headers(init?.headers).get('Authorization'), 'Bearer test-token');
      return Response.json({ selectedLocation: palani, categories });
    };
    const result = await mobileApi.getAreaValuation(palani, 'test-token');
    assert.equal(result.categories[0].central?.perCent, 200000);
    assert.equal(result.categories[1].status, 'Queued');
    assert.equal(result.categories[2].central, null);

    global.fetch = async () => Response.json({ selectedLocation: palani, categories: [
      { ...categories[0], origin: 'Live', expiresUtc: null }, ...categories.slice(1),
    ] });
    assert.equal((await mobileApi.getAreaValuation(palani, 'test-token')).categories[0].origin, 'Live');

    global.fetch = async () => Response.json({ selectedLocation: bhavani, categories });
    await assert.rejects(mobileApi.getAreaValuation(palani, 'test-token'), /could not be verified/);
    global.fetch = async () => Response.json({ selectedLocation: palani, categories: [
      { ...categories[0], expiresUtc: new Date(Date.now() - 1000).toISOString() }, ...categories.slice(1),
    ] });
    await assert.rejects(mobileApi.getAreaValuation(palani, 'test-token'), /could not be verified/);
  } finally {
    global.fetch = original;
  }
});

test('area valuation accepts a labeled Claude range and rejects missing bounds', async () => {
  const original = global.fetch;
  const row = {
    ...categories[0], origin: 'Live', expiresUtc: null, provider: 'Claude',
    sourceCategory: 'ClaudeIndicativeEstimate', evidenceType: 'ClaudeIndicativeEstimate',
    coverage: { policy: 'ClaudeIndicativeRange' }, reliability: 'Low',
    low: { perCent: 100000, perSqFt: 229.57, perAcre: 10000000 },
    high: { perCent: 300000, perSqFt: 688.71, perAcre: 30000000 },
  };
  try {
    global.fetch = async () => Response.json({ selectedLocation: bhavani, categories: [row, ...categories.slice(1)] });
    const result = await mobileApi.getAreaValuation(bhavani, 'test-token');
    assert.equal(result.categories[0].low?.perCent, 100000);
    assert.equal(result.categories[0].high?.perCent, 300000);

    global.fetch = async () => Response.json({
      selectedLocation: bhavani, categories: [{ ...row, high: null }, ...categories.slice(1)],
    });
    await assert.rejects(mobileApi.getAreaValuation(bhavani, 'test-token'), /could not be verified/);
  } finally {
    global.fetch = original;
  }
});

test('area valuation preserves regional points and unavailable evidence diagnostics', async () => {
  const original = global.fetch;
  try {
    global.fetch = async () => Response.json({
      selectedLocation: palani,
      categories: [
        { ...categories[0], origin: 'Live', expiresUtc: null, low: null, high: null,
          localityScope: 'BroaderMarket', coverage: { policy: 'AreaLevelIndicativeRate' } },
        { ...categories[1], origin: 'Live', status: 'Unavailable', totalCandidateCount: 1,
          usableComparablesCount: 0, rejectedComparablesCount: 1, rejectionReasons: ['Missing asking price'] },
        ...categories.slice(2),
      ],
    });
    const result = await mobileApi.getAreaValuation(palani, 'offline-token');
    assert.equal(result.categories[0].localityScope, 'BroaderMarket');
    assert.equal(result.categories[0].central?.perCent, 200000);
    assert.equal(result.categories[0].high, null);
    assert.equal(result.categories[1].rejectedComparablesCount, 1);
    assert.deepEqual(result.categories[1].rejectionReasons, ['Missing asking price']);
    assert.equal(result.categories[1].central, null);
  } finally {
    global.fetch = original;
  }
});

test('Tavily-backed valuation retains point estimates, source details and unavailable categories', async () => {
  const original = global.fetch;
  try {
    global.fetch = async () => Response.json({
      selectedLocation: palani,
      researchDate: '2026-12-04',
      categories: categories.map((row, index) => index === 0 ? {
        ...row, origin: 'Live', expiresUtc: null, provider: 'Claude',
        low: null, high: null, reliability: 'Low', localityScope: 'NearbyMarket',
        usableComparablesCount: 1, sources: [{ source: 'Fixture listing', url: 'https://example.com/listing' }],
        coverage: { policy: 'AreaLevelIndicativeRate' },
        extentValues: [{ label: '1 cent', extentInCents: 1, centralTotalInr: 200000 }],
      } : { ...row, status: 'Unavailable', localityScope: 'Insufficient', usableComparablesCount: 0 }),
      diagnostics: { research: { provider: 'Tavily', searches: 5, extractionSuccesses: 1 } },
      nearbyComparisons: [{ propertyExtent: '1 acre 41 cents', normalizedPricePerCentInr: 200000,
        isValidatedEvidence: true, sourceUrl: 'https://example.com/listing' }],
      developmentAssessment: { status: 'Unknown', growthIndicators: [], sources: [] },
    });
    const result = await mobileApi.getAreaValuation(palani, 'offline-token');
    assert.equal(result.categories.filter(row => row.status === 'Available').length, 1);
    assert.equal(result.categories[0].low, null);
    assert.equal(result.categories[0].high, null);
    assert.equal(result.categories[0].extentValues?.[0]?.centralTotalInr, 200000);
    assert.equal(result.categories[0].sources?.[0]?.url, 'https://example.com/listing');
    assert.equal(result.nearbyComparisons?.[0]?.isValidatedEvidence, true);
    assert.equal(result.developmentAssessment?.status, 'Unknown');
  } finally {
    global.fetch = original;
  }
});

test('nearby listings use only the spatial endpoint and return an empty result without a fallback', async () => {
  const original = global.fetch;
  try {
    const requested: string[] = [];
    global.fetch = async input => {
      const url = new URL(String(input));
      assert.ok(url.pathname.endsWith('/properties/map'));
      requested.push(url.searchParams.get('latitude')!);
      const longitude = url.searchParams.get('longitude');
      assert.equal(longitude, url.searchParams.get('latitude') === '10.45' ? '77.5161' : '77.684');
      return Response.json({ items: longitude === '77.684' ? [{ id: 'bhavani-listing' }] : [] });
    };
    assert.deepEqual(await mobileApi.getNearbyAskingListings(palani), []);
    assert.equal((await mobileApi.getNearbyAskingListings(bhavani))[0].id, 'bhavani-listing');
    assert.deepEqual(requested, ['10.45', '11.4471']);
    global.fetch = async () => Response.json([], { status: 503 });
    await assert.rejects(mobileApi.getNearbyAskingListings(palani), /could not be loaded/);
  } finally {
    global.fetch = original;
  }
});

test('the development preview uses the local fixture host and the normal client rejects synthetic prices', async () => {
  const original = global.fetch;
  const fixture = {
    selectedLocation: bhavani, isSynthetic: true,
    categories: categories.map(row => ({ ...row, origin: 'Fixture', expiresUtc: null })),
  };
  try {
    Object.assign(globalThis, { __DEV__: true });
    global.fetch = async (input, init) => {
      assert.equal(String(input), 'http://127.0.0.1:5057/api/v1/estimates/area-market');
      assert.equal(new Headers(init?.headers).has('Authorization'), false);
      assert.equal(init?.redirect, 'error');
      return Response.json(fixture);
    };
    assert.equal((await mobileApi.getDevelopmentAreaValuation(bhavani)).isSynthetic, true);
    global.fetch = async () => Response.json(fixture);
    await assert.rejects(mobileApi.getAreaValuation(bhavani, 'test-token'), /could not be verified/);
    global.fetch = async () => Response.json({ ...fixture, isSynthetic: false });
    await assert.rejects(mobileApi.getDevelopmentAreaValuation(bhavani), /could not be verified/);
    Object.assign(globalThis, { __DEV__: false });
    global.fetch = async () => { throw new Error('Fixture request reached network in production'); };
    await assert.rejects(mobileApi.getDevelopmentAreaValuation(bhavani), /development build/);
  } finally {
    Reflect.deleteProperty(globalThis, '__DEV__');
    global.fetch = original;
  }
});

test('area valuation maps billing, provider, timeout, and network errors to customer-safe messages', async () => {
  const original = global.fetch;
  try {
    global.fetch = async () => Response.json(
      { error: 'OpenAI billing or credit balance is exhausted. x-request-id=req_123', code: 'BillingExhausted' },
      { status: 402 }
    );
    await assert.rejects(
      mobileApi.getAreaValuation(palani, 'test-token'),
      (err: any) => err?.message === 'This feature is temporarily unavailable. Please try again later.' &&
        !String(err?.message).includes('req_123') &&
        !String(err?.message).includes('OpenAI')
    );

    global.fetch = async () => Response.json(
      { error: 'OpenAI upstream server error (HTTP 520)', code: 'UpstreamServerError' },
      { status: 502 }
    );
    await assert.rejects(
      mobileApi.getAreaValuation(palani, 'test-token'),
      /The service is temporarily unavailable/
    );

    global.fetch = async () => Response.json({ error: 'Timeout' }, { status: 504 });
    await assert.rejects(
      mobileApi.getAreaValuation(palani, 'test-token'),
      /took too long/
    );

    global.fetch = async () => { throw new Error('Network request failed'); };
    await assert.rejects(
      mobileApi.getAreaValuation(palani, 'test-token'),
      /trouble connecting/
    );
  } finally {
    global.fetch = original;
  }
});

test('area valuation preserves all 5 categories, extentValues, developmentAssessment, and sources', async () => {
  const original = global.fetch;
  try {
    const fullCategories = AREA_CATEGORIES.map((category, idx) => ({
      category,
      status: idx < 4 ? 'Available' : 'Unavailable',
      low: idx < 4 ? { perCent: 200000, perSqFt: 459.14, perAcre: 20000000 } : null,
      central: idx < 4 ? { perCent: 250000, perSqFt: 573.92, perAcre: 25000000 } : null,
      high: idx < 4 ? { perCent: 300000, perSqFt: 688.71, perAcre: 30000000 } : null,
      sourceCategory: idx < 4 ? 'AdvertisedAskingPrice' : null,
      provider: 'OpenAI',
      origin: 'Live',
      lastUpdatedUtc: new Date().toISOString(),
      expiresUtc: null,
      coverage: { policy: 'AreaLevelAskingRates', researchDate: '2026-12-01' },
      reliability: idx < 4 ? 'Moderate' : null,
      limitation: idx < 4 ? 'Based on active asking listings.' : 'No industrial listings found.',
      sources: idx < 4 ? [{ source: '99acres', url: 'https://www.99acres.com/erode', observationDateUtc: '2026-12-01' }] : [],
      extentValues: idx < 4 ? [{ label: '1 cent', extentInCents: 1, lowTotalInr: 200000, centralTotalInr: 250000, highTotalInr: 300000 }] : null,
    }));

    global.fetch = async () => Response.json({
      selectedLocation: palani,
      locality: 'Erode',
      district: 'Erode',
      state: 'Tamil Nadu',
      researchDate: '2026-12-01',
      priceBasis: 'AdvertisedAskingPrices',
      categories: fullCategories,
      developmentAssessment: {
        status: 'Moderately Developing',
        summary: 'Steady residential and commercial expansion.',
        confidence: 'Moderate',
        growthIndicators: ['Ring road connectivity'],
        sources: [],
      },
      locationAdvantages: ['NH-544 access'],
    });

    const result = await mobileApi.getAreaValuation(palani, 'test-token');
    assert.equal(result.categories.length, 5);
    assert.equal(result.categories[0].extentValues?.[0]?.centralTotalInr, 250000);
    assert.equal(result.categories[4].status, 'Unavailable');
    assert.equal(result.developmentAssessment?.status, 'Moderately Developing');
    assert.deepEqual(result.locationAdvantages, ['NH-544 access']);
  } finally {
    global.fetch = original;
  }
});

test('expired saved prices display only as explicitly labelled older evidence-backed research', async () => {
  const original = global.fetch;
  const row = {
    ...categories[0], origin: 'Cache',
    expiresUtc: new Date(Date.now() - 60_000).toISOString(), usableComparablesCount: 2,
  };
  try {
    global.fetch = async () => Response.json({
      selectedLocation: palani, cacheStatus: 'OlderResearch', researchDate: '2026-12-08',
      categories: [row, ...categories.slice(1)],
    });
    const saved = await mobileApi.getAreaValuation(palani, 'test-token');
    assert.equal(saved.cacheStatus, 'OlderResearch');
    assert.equal(saved.researchDate, '2026-12-08');
    assert.equal(saved.categories[0].usableComparablesCount, 2);
    assert.equal(saved.categories[0].central?.perCent, 200000);

    global.fetch = async () => Response.json({
      selectedLocation: palani, cacheStatus: 'OlderResearch', researchDate: '2026-12-08',
      categories: [{ ...row, usableComparablesCount: 0 }, ...categories.slice(1)],
    });
    await assert.rejects(mobileApi.getAreaValuation(palani, 'test-token'), /could not be verified/);
  } finally {
    global.fetch = original;
  }
});

test('transient valuation retry is bounded and preserves the same usage key', async () => {
  const original = global.fetch;
  const keys: string[] = [];
  try {
    global.fetch = async (_, options) => {
      keys.push(JSON.parse(String(options?.body)).idempotencyKey);
      return Response.json({ code: 'UpstreamServerError' }, { status: 502 });
    };
    await assert.rejects(mobileApi.getAreaValuation({ latitude: 10.45, longitude: 77.5161 }, 'test-token', undefined, 'same-key'));
    assert.deepEqual(keys, ['same-key', 'same-key']);
  } finally {
    global.fetch = original;
  }
});
