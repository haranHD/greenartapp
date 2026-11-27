# GreenArt area market valuation

## Architecture and reuse

The original ASP.NET Core API, PostgreSQL/PostGIS, EF Core, admin web and mobile applications remain the implementation base. The [stabilization audit](BACKEND_AUDIT_AND_STABILIZATION.md) found that the old registry engine could mix CSV/manual provenance and that older Gemini estimates could fall back to invented district or tier prices. Those paths remain inactive. The new endpoint calls neither the registry nor the direct Gemini estimator. Legacy valuation, CSV, broker range, marketplace, authentication and seller contracts retain their stabilized behavior.

The new flow accepts a pin, resolves administrative labels with Google geocoding, queries compatible stored snapshots by category and queues missing categories. A .NET hosted worker runs the existing authorized-source Gemini adapter. Existing `PriceResearch` registrations identify source pages and permission attestations. Existing `AuditEvents` record refresh control and invalidation decisions. Previous research rows and broker opinions remain separate and are never promoted into the new cache.

## Provider and activation

The workspace selects `gemini-3-flash-preview` through `GEMINI_MODEL`. The deployed model can differ. The adapter resolves `PriceResearch:Gemini:Model`, then `PRICE_RESEARCH_GEMINI_MODEL`, then `GEMINI_MODEL`. `PRICE_RESEARCH_GEMINI_REVIEW_MODEL` can choose a review model. Configuration was inspected locally with paid calls disabled. Account-level model access, billing, quotas and production provider terms have not been verified.

The adapter calls Gemini `generateContent` v1beta using authorized HTTPS source excerpts and a JSON reply contract, then re-retrieves the evidence and submits a separate consistency review when enough evidence survives. The request carries the pin, available locality, taluk, district and state, category, geographic radius and UTC research date. The initial operation covers all five categories. The worker calls the existing category-scoped adapter only for scheduled categories. It requests neither open-web search nor Google Maps grounding.

Google Search grounding provides citations when configured. Its terms restrict shared storage, reuse and mining of grounded results. The area database does not ingest Search or Maps grounding payloads. Establish applicable Gemini, site/source and Google Maps Platform geocoding permissions for retrieval, processing, persistence, commercial display, retention and any future training before activation. Record the applicable terms and explicit scope of each source grant. The persistence switch defaults to false. No ML export or training is implemented. [Gemini API terms](https://aistudio.google.com/docs/terms) · [Google Search grounding configuration](https://aistudio.google.com/docs/google-search)

For single-request research with separate source grants and no snapshot storage, see the [live research permission and verification report](LIVE_LAND_MARKET_RESEARCH.md).

### Configuration

| Configuration key | Default | Effect |
| --- | --- | --- |
| `AreaValuation__AuthorizedPersistence` | `false` | Permission gate for public reuse, persistence and provider research. Off means no location or snapshot writes from the customer endpoint. |
| `AreaValuation__RefreshEnabled` | `false` | Deployment switch for queueing/processing customer, automatic and administrator refreshes. Active administrators can also pause refresh through the API. Both switches must permit a job. |
| `AreaValuation__DailyResearchCalls`, `AreaValuation__MonthlyResearchCalls` | `0`, `0` | Maximum reserved Gemini calls in the UTC day and calendar month. A category attempt reserves two calls before provider activity. |
| `AreaValuation__MaxRadiusMeters` | `1000` | Bounds anchor matching and evidence coverage. Existing source registrations have their own radius limit. |
| `AreaValuation__CacheDays` | `30` | Maximum validity after research, further limited by underlying observation age. |
| `AreaValuation__MaxObservationAgeDays` | `90` | Maximum age of each observation at reuse and storage. Existing adapter freshness checks also apply. |
| `AreaValuation__CooldownMinutes` | `120` | Earliest retry time for unavailable categories and base for transient backoff. |
| `MARKET_RESEARCH_SOURCE_MODE` | `AuthorizedEvidence` | Required provider research mode. |
| `PRICE_RESEARCH_ENABLED` and existing Gemini/geocoding settings | Existing values | Existing integration configuration. Store credentials in the deployment secret store. |

Only enable persistence and paid refresh when authorization and deployment configuration are confirmed. Existing admin source registrations must come from an identified, currently active administrator. The new flow also requires retrievable URLs without query strings or fragments, category and locality/district/taluk match, and explicit retrieval/storage and public-display attestations.

## Data model and migrations

`20261124163442_AddAreaMarketValuation` adds two tables. The location table stores the immutable selected pin, PostGIS geography, available administrative identity, first/last search times and category hit/miss counts. A GiST index supports radius filtering and a unique key protects exact pin and identity. Research rows serve as durable refresh attempts and immutable completed valuations, linked to the location with a restrictive foreign key. Each row has its category, lifecycle dates, lease, usage reservation, provider/prompt/methodology identifiers, status, due time, UTC expiration and optional monetary rates. Its JSONB evidence stores a bounded array of permitted original INR asking amounts, areas and units, normalized rates, source URLs, coordinates and observation dates. Publication date is unavailable as a separate field from the current adapter. Evidence references and observations are deduplicated before aggregation.

A partial unique index permits one queued or running attempt per location and category. Additional indexes cover due work, calendar usage and location/category history. The EF scaffold initially detected unrelated Greenot model drift. This migration includes only the two area-market tables and indexes. Existing migrations and history retain their schema. Apply the migration through the normal reviewed schema workflow before enabling persistence.

## Geographic matching and rates

- The customer pin must be within the Tamil Nadu bounding box. It is echoed at its original precision. Strict reverse geocoding omits guessed district, state, locality and landmark values.
- Research requires a resolved locality, known Tamil Nadu district and Tamil Nadu state. Taluk is optional for the exact point. Reuse at a different pin requires matching normalized locality, taluk, district and state, and both the original anchor and all supporting observations must cover the requested pin. The query uses PostGIS geography for candidate filtering and geographic distance for evidence checks. An original anchor stays fixed as new pins are searched, so matching cannot expand by chaining.
- Matching administrative labels is a boundary proxy. The system has no official polygon or land-use layer and cannot identify the selected parcel's legal classification. Sparse or imprecise source geography results in unavailable categories.
- Two distinct, retrieved, dated, authorized INR asking observations are required. Gemini's separate review must accept the observations. The service checks category, registered URL, source basis, geographic radius, taluk when known, date and normalization, and ignores the model's proposed price range/confidence. Exact URL and observation fingerprints prevent basic duplication. Syndicated listings with changed metadata can still look independent.
- Low and high are the minimum and maximum supported observations. Central is the median of decimal INR/cent rates. INR/sq.ft divides by 435.6 and INR/acre multiplies by 100. No parcel total is calculated. Each rate is indicative asking evidence with a distinct provenance label. Broker opinions, statutory guidelines and verified transactions remain separate. Verified completed transactions are the preferred future training targets, subject to rights and data quality.

## Refresh and cost protection

Customer requests return the current eligible categories immediately from the database. Missing categories can be queued in one operation. Near pins with the same resolved identity can wait for in-progress work within a quarter of the configured radius and retry if resulting evidence cannot cover them. The worker claims due jobs by search frequency and then due time. PostgreSQL transaction advisory locks serialize queue and reservation changes across instances. The status index and lease prevent overlapping attempts for one anchor/category. The existing provider has per-call deadlines and the worker passes a cancellation token with a 115-second deadline. An abandoned attempt becomes a recorded failure after its five-minute lease, and a later attempt can retry. A process failure after a provider accepted a request can still incur charges before its result is committed. That attempt remains charged against the local reservation budget.

The scheduler polls every ten seconds while the application is running, claims one category per worker pass and appends replacement attempts when the prior result expires. It retries transient failures with exponential backoff, then reschedules at the normal cache interval after three immediate retries. Missing or insufficient evidence uses the configured cooldown. Exhausted budgets leave due work eligible for the next budget window and observable in admin history. A paused or stopped host consumes no new refresh slots. The service keeps previous snapshots for history and excludes expired or invalidated rows from public prices. The local budgets govern this worker, and provider-level quotas must cover any independent Gemini consumers.

## API handoff

### Customer request

`POST /api/v1/estimates/area-market` accepts an authenticated active account and uses the existing estimation rate limiter.

```json
{"latitude": 11.4471, "longitude": 77.684}
```

HTTP 200 returns `selectedLocation`, optional `locality`, `taluk`, `district`, `state`, and exactly five `categories` records. `Available` includes three optional rate objects with `perCent`, `perSqFt`, `perAcre` in INR. The item also includes `sourceCategory`, `provider`, `researchedUtc`, `lastUpdatedUtc`, `expiresUtc`, `coverage`, `sources`, `reliability`, `limitation` and `origin`. `origin: "Cache"` identifies a persisted result, even when the worker first completed it moments ago. The update time identifies that fresh completion. `Queued`, `Running` and `Unavailable` carry null price fields. For an available category, `coverage` contains `radiusMeters` and `policy`. Each `sources` entry contains `source`, `url`, `observationDateUtc`, `originalPrice`, `originalArea`, `originalAreaUnit` and `perCent`. The public response omits observation coordinates and permission references. Partial success is a normal response. HTTP 400 indicates invalid coordinates, 401 missing authentication, 403 an inactive or unauthorized account and 429 the rate limit.

Example projection of a partial response with two of the five category records shown. Numbers are synthetic contract examples.

```json
{
  "selectedLocation": {"latitude": 11.4471, "longitude": 77.684},
  "locality": "Bhavani",
  "taluk": "Bhavani",
  "district": "Erode",
  "state": "Tamil Nadu",
  "categories": [
    {
      "category": "Residential",
      "status": "Available",
      "central": {"perCent": 200000, "perSqFt": 459.14, "perAcre": 20000000},
      "sourceCategory": "AdvertisedAskingPrice",
      "provider": "Gemini",
      "researchedUtc": "2026-11-24T10:00:00Z",
      "lastUpdatedUtc": "2026-11-24T10:00:00Z",
      "expiresUtc": "2026-12-24T10:00:00Z",
      "reliability": "SourceCheckedAskingObservations",
      "origin": "Cache"
    },
    {"category": "Commercial", "status": "Queued", "central": null}
  ]
}
```

Use the selected map pin, independently of device GPS. Render a row for each category, use the per-category state and show provenance and expiry. Poll with backoff only for queued or running categories. Continue to use the existing separate marketplace API for seller listings. The mobile valuation screen now uses this route and polls pending categories. Admin valuation and legacy callers retain the prior contracts. The admin controls require frontend integration. See the [runtime fix report](VALUATION_RUNTIME_FIX_REPORT.md) for the mobile contract and PostGIS map verification.

### Administrator API

All routes below use `/api/v1/admin/area-market` and require a bearer-authenticated, active administrator.

| Method and path | Result |
| --- | --- |
| `GET /locations?offset=0` | Search frequency, pin, administrative labels and cache counts |
| `GET /locations/{id}/research?offset=0` | Current and historical attempts, dates, evidence metadata, errors, due times and usage |
| `GET /research/{id}/evidence` | Stored source observations |
| `GET /usage` | Reserved calls, reported calls/tokens, expired/failed/queued/overdue counts and category hits/misses |
| `PUT /refresh` with `{"enabled":false}` | Persistent refresh pause/resume, recorded in the audit trail |
| `POST /locations/{id}/refresh?category=Residential` | Queue a category or, with no category, all five. Existing active attempts are reused. |
| `POST /research/{id}/invalidate` with `{"reason":"Source authorization was withdrawn"}` | Audited invalidation, also preventing older results for that anchor/category from resurfacing |

Admin quality review uses evidence and invalidation. No action promotes model-assisted output or asking observations to verified sale status.

## Files and verification

Application changes are in `Greenart.Api/Pricing/AreaValuation*.cs`, `Program.cs`, the geocoding interface and Google geocoding adapter. Domain and persistence changes are in `AreaMarketLocation.cs`, `AreaMarketConfiguration.cs`, `LandPriceDbContext.cs`, the additive migration and EF snapshot. `AreaValuationTests.cs` exercises the API, evidence validator and PostGIS job lifecycle. No mobile or admin UI files were changed by this implementation.

The final run passed 276 unit tests and 113 of 115 integration tests, with zero skips. All seven new area tests passed. Disposable PostgreSQL 16/PostGIS databases applied the additive migration. The new tests used mocked provider responses and covered authenticated location-only input, missing labels, invalid pins, rate limiting, unsupported evidence, concurrent queue requests and workers, cache reuse, partial results, geographic and administrative mismatch, unit conversion, expiry, orphaned refresh leases, provider timeouts, retry recovery, retained history and pause. No paid provider calls were made.

Two failures reproduce the previously audited marketplace behavior. The legacy listing route accepts an unapproved seller and legacy moderation accepts a placeholder pin. These are outside the valuation change. Production account access, source permission and rollout have yet to be confirmed.

The PostGIS valuation test requires `GREENART_AREA_TEST_DB` pointing to the dedicated disposable `greenart_area_test` database, using a Unix socket directory prefixed `/tmp/greenart-area.`. The existing Phase 2 and Phase 3 tests have their own disposable database settings.
