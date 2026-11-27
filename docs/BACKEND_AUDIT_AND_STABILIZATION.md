# GreenArt backend audit and stabilization

## Scope and architecture

The original `greenartapp` repository was clean at audit start. It contains an ASP.NET Core 8 Minimal API, application and domain layers, EF Core with PostgreSQL/PostGIS, a React/Vite admin client, and an Expo/React Native mobile client. The clients use versioned HTTP APIs and shared TypeScript types. The EF model and migrations define the main API schema. Supabase SQL and older Greenot/pilot components also exist and should be reconciled with the deployment inventory before cleanup. Architecture, security, source, deployment, and handover documentation describe several generations of the system. Runtime route registration and client call sites determined the findings below.

## Read-only findings

| Module | Implementation and gaps |
| --- | --- |
| Land valuation | Admin uses `estimates/calculate`. Mobile valuation uses authenticated `pricing/research` with `liveValuation: true`. The API also exposes AI intelligence and historical market/broker range contracts. The previous numerical paths are unsuitable for release. |
| Location | Google Places server proxy exposes autocomplete, details, and reverse geocoding. The chosen pin is passed as coordinates independently of device GPS. Reference localities have a separate registry path. Provider configuration, attribution, quotas, and production behavior require environment checks. |
| Authentication | Email OTP registration, password login, verified Google identity, JWT, refresh and revocation, profile and password change are implemented. The bearer handler validates access tokens and claims. Enforcement of current account status and role varies by endpoint. |
| Sell | Authenticated customer applications support correction and administrator review. Seller status gates listing creation. Decisions record administrator identity and notes. Suspension and ownership checks exist in the marketplace services. Seller approval establishes platform access. Legal title requires its own verification. |
| Property verification | Draft, revision submission, media, approve/reject, withdrawal and sale status are implemented. Public discovery and interactions share an eligibility query. Legacy moderation uses the current marketplace workflow. Legacy creation can bypass seller approval and substitute placeholder coordinates. Review notes and audit events can record manual broker cross-checks. |
| Marketplace | Browse and map support filters, stable pagination, and price/area sorting. Public responses include original/normalized asking prices and approximate coordinates. Browse and map limit visibility to published listings with an eligible seller and sale status. Under-negotiation inventory remains visible and is labeled. |
| Favourites and enquiries | Authenticated favourites and buyer history exist. Sellers can manage their own enquiries and administrators can list them. Duplicate controls and ownership checks deserve real PostgreSQL concurrency verification. Buyer history uses the legacy route. |
| Administration | Seller applications, moderation, users list, enquiries, reports and audit history exist across several route groups. General user lifecycle management, report resolution, and a consolidated audit/dashboard contract need release-scope review. Historical surveys are a separate legacy workflow. |

### Pricing execution paths before stabilization

- `estimates/calculate` used the database engine for nearby verified sale records and guideline/asking references. CSV, manual, and seeded records share the registry schema. Source category and verification gates did not make the registry independent of those ingestion paths. On insufficient evidence, the API reverse-geocoded the pin and promoted a Gemini estimate into a success response, including implied percentiles and generated metadata.
- `estimates/ai-intelligence` reused the database engine. It returned stored observations for small samples and engine prices with or without Gemini commentary for stronger samples.
- Mobile live research checked a rounded-coordinate cache, nearby registry sales, marketplace asking prices, stored research, direct Gemini estimation, and grounded research. The direct estimation service could generate district/tier fallback prices without verified comparable evidence. The non-live research mode could return saved or freshly researched ranges and direct consumers to registry valuation.
- `pricing/market-range` returned approved broker opinions or AI-reviewed asking ranges from persisted research. `pricing/broker-range` returned administrator-entered broker ranges. Public evidence links could surface saved price observations. These outputs are separate from seller-entered marketplace asking prices.
- LandLens resolves parcels and supplies statutory guideline values/history when credentials and upstream access are available. Guidelines are statutory references. Gemini grounded research uses administrator-authorized source pages, numeric and location checks, and a model review step. It still represents advertised asks, and model agreement cannot verify a market sale. No provider or fallback in the audited customer paths establishes a reliable live market price.
- Spreadsheet-derived and seeded fixtures, CSV upload, manual land record writes, broker observations and synthetic/pilot artifacts were reviewed as separate potential sources. The active import route handled multipart CSV, including dry runs. No independent Excel-upload route was found in the API route inventory.

### Security and data review

- Legacy registry, users, survey, LandLens, and price-research administration accept a shared administrator key where configured. This weakens individual accountability and leaves legacy routes dependent on claim lifetime for role changes. Current seller/property administration has stronger active-account checks. Review JWT issuer, audience, lifetime, key rotation, and revocation uniformly. The admin browser client contains a hardcoded shared-key fallback. Confirm deployed key settings privately and revoke any exposed key.
- Startup initialization can automatically migrate with `DATABASE_URL` or Development and includes a legacy schema synchronization path. Review production startup defaults and separate schema deployment from app startup.
- Seller evidence is held behind owner/admin flows. Property documents have explicit access checks and public responses omit private media details. Review protected-file serving, storage limits, malware scanning, and retention. Legacy public land-record responses require a field-by-field review for overly precise pins and provenance.
- Rate limits exist for authentication, estimation, external integration and selected writes. Review coverage for enquiries, favourites, reports and authenticated edits, as well as proxy address configuration and distributed enforcement.
- EF mappings show foreign keys, unique email/Google subjects and refresh-token digests, listing request idempotency, and GiST indexes on registry and marketplace locations. Pricing money uses decimal precision, commonly `numeric(18,2)`, and land area retains original units. Enquiries have lookup indexes. Confirm actual constraints and duplicate counts on a safe database copy. This audit measured neither deployed data nor query plans.
- Map browse uses PostGIS geography with spheroid distance on intentionally rounded public points. Radius membership can differ near the boundary compared with a private survey pin. The API orders by requested price/area/publication sort and supplies neither nearest-first sorting nor per-listing distance. Do not infer exact location from the public map.

### Additional release findings

- **Seller approval bypass.** The legacy marketplace create adapter can automatically approve an active account when the approved-seller lookup fails. The fallback can replace the current application even when an active account has a suspended seller profile. The mobile API client still submits through this adapter. The draft API enforces approval.
- **Placeholder location publication.** Legacy listing creation substitutes a fixed map point when coordinates are missing. The moderation workflow can approve a listing at that point. Require an explicitly confirmed, valid location and re-review affected legacy listings.

- The legacy survey confirmation handler writes broker identity and phone into land-record provenance. Public list, nearby and detail routes serialize those provenance fields. Treat historical exposure as a release blocker and assess affected records privately.
- The custom JWT validator checks issuer and audience when those claims are present. Require both explicitly and standardize current-account authorization for privileged routes. Passwords use salted PBKDF2-SHA256 and fixed-time comparison. Hash parameters are fixed in code and need a versioned upgrade path. Refresh tokens are stored as digests and rotated. Refresh reuse revokes outstanding tokens and logout revokes the supplied refresh token. Rotation currently has no row lock or concurrency token on the read/revoke/write path. Verify concurrent refresh and access-token invalidation semantics.
- Buyer enquiry creation locks involved users on PostgreSQL, rejects self-enquiries, and applies duplicate and rate windows. Favourites use a composite key and idempotent owner mutations. Buyer enquiry history is currently unpaginated.
- Admin research statistics loads and deserializes the grounded report set to compute usage. Case-folded substring marketplace search and reporting queries warrant execution-plan review at representative volumes.
- The current mobile valuation screen submits a pin with category omitted. Preserve its pin-only request while Gemini reviews how category, extent and characteristics should be collected for eventual live valuation. The original DTOs, listing inputs and conversion logic remain available.

## Stabilization changes and API compatibility

| Existing route | Current behavior |
| --- | --- |
| `POST /api/v1/estimates/calculate` | HTTP 200 with `NoLiveMarketData` in the existing insufficient-data envelope. It echoes the selected point and requested radius. Counts are zero, numeric price fields are absent and reference prices are null. |
| `POST /api/v1/estimates/ai-intelligence` | HTTP 200 with `NoLiveMarketData`, null rates and no price observations. It echoes supplied location and category. |
| `POST /api/v1/pricing/research`, live mode | Existing authenticated contract with `NoLiveMarketData`, `price: null`, and `unavailableReason: ValuationDisabled`. It preserves the selected point and supplied location label. |
| Same route, legacy research mode | Existing envelope with `NoEstimate`, null range and research ID. No job, provider call, cache lookup or research row is created. |
| `GET /api/v1/pricing/market-range` and `/broker-range` | HTTP 200 with `range: null` and an unavailable status/message. |
| `GET /api/v1/pricing/research/{id}/evidence` | HTTP 410. Internal administrative evidence and audit history remain readable through the existing admin routes. |
| `POST /api/v1/land-records/import/csv` | HTTP 410 for authorized commits and dry runs, HTTP 401 without administrator authorization. The handler binds no file and invokes no importer. |
| Legacy marketplace list/detail | The historical market median field is null in public responses. Seller asking prices remain present. |

The customer pricing handlers no longer depend on the estimation engine, CSV importer, direct Gemini estimator, comparable repositories, stored market ranges, or LandLens. Historical registry reads, manual registry management, CSV template/history reads, distinct statutory tooling and administrative research remain available. Their outputs have no active route into numerical valuation. Historical admin approval of a research exercise records a decision without publishing a public price range. There are no schema changes.

### Nearby seller asking prices

Use `GET /api/v1/properties/map?latitude=11.4471&longitude=77.684&radiusMeters=1000&page=1&pageSize=20` with the valuation form's selected point. Use the returned asking price and its `AdvertisedAskingPrice` category. Browse, map, detail, favourites and new enquiries use the same public listing eligibility rule. Sold, withdrawn, suspended-seller and unreviewed results are excluded. Query result membership uses the public, rounded coordinates and exact distances are unavailable in the response. Seller asking prices are a separate result set with no aggregation into valuation.

### Files modified

- API: `Program.cs`, `Pricing/{MobilePriceResearchEndpoints,PriceResearchEndpoints,GroundedResearchEndpoints}.cs`, `Marketplace/PropertyResponses.cs`.
- HTTP regression tests: `AiIntelligenceEndpointHttpTests.cs`, `CsvImportEndpointHttpTests.cs`, `LocalityEndpointsHttpTests.cs`, `PriceResearchHttpTests.cs`. Assertions for retired public pricing behavior were replaced with unavailable-contract and no-provider/no-write assertions. Internal research moderation coverage remains.
- Documentation: this report, repository `docs/PROJECT_CONTEXT.md`, and the workspace-level `PROJECT_CONTEXT.md`.

## Backend roadmap

| Priority | Work |
| --- | --- |
| P0 | Close legacy seller auto-approval and suspension bypasses. Gate legacy admin actions on authenticated, active administrators and record the authenticated actor. Remove the browser key fallback and rotate any exposed credentials. Inspect and remove private broker contact information from public registry projections. Require expected JWT claims and recheck account state for privileged actions. Decouple startup from schema changes. |
| P1 | Confirm production Google Places and map-key restrictions with the configured environment. Require an explicitly confirmed pin for legacy listings, and address title-evidence handling and report resolution. Validate the nearby asking-price integration against real listing volume and the selected pin. Keep numeric valuation offline until a separately approved methodology exists. |
| P2 | Version password hashes, verify token-family replay handling and session revocation semantics, review distributed quotas and proxy settings, paginate buyer history and research statistics, and profile PostGIS/search queries on a safe copy. Reconcile constraints, duplicate records, migrations and Supabase artifacts with deployment inventory. |
| P3 | Consolidate admin audit and dashboard views and remove unused pilot components after retention review. |
| Deferred | Broker dashboard, broker assignment, commissions, payments, settlements, and pan-India rollout. Use existing internal moderation notes and audit records for manual broker cross-checks. |

### Safe cleanup sequence

Inventory scripts, admin screens, contracts, and repositories that still reference the old importer, direct Gemini price estimator, legacy statistical/Greenot engines, pilot fixtures and seeders. Review usage of historical estimates, import batches, evidence, source documents and research records before marking them archival. Remove inactive execution code only after confirming remaining callers and retention needs. Review any eventual schema removal separately against a verified backup and a disposable restore.

## Gemini handoff

- Show the unavailable response as a temporary service state. Remove stale text implying insufficient local comparables are the cause. Keep the existing location selection and suppress any guideline or pricing fallback in the valuation result area.
- Use marketplace map results to show nearby asking prices below the unavailable result. Keep the selected pin as the centre. Label asking prices and under-negotiation status explicitly.
- Hide CSV import and dry-run actions. If needed, retain import history in a clearly historical view. Hide public AI generation and evidence actions while numerical valuation is paused.
- Review legacy valuation history and reports, home text promising live estimates, and mock listing price displays so prior figures are not shown as current valuations.
- Coordinate with the approved backend fix before switching mobile listing submission to the seller application and draft/submit workflow. Current legacy mobile/admin call sites still need an integration pass.

## Verification

| Run | Actual result |
| --- | --- |
| Original revision, existing backend suite with startup initialization disabled | 276 unit passed. 121 integration passed, 6 skipped pending disposable PostgreSQL/PostGIS. The API test host loaded local environment settings and made Gemini calls during this initial baseline. |
| Stabilized revision, backend units | 276 passed, 0 failed. Area/unit conversions, authentication and historical code tests are included. |
| Stabilized revision, backend integration with PostgreSQL 16 and PostGIS | 106 passed, 2 failed, 0 skipped. Existing migrations were applied to two new disposable databases. Regression host settings disabled application startup initialization and isolated provider credentials from the workspace. |
| Original revision `f241dd7`, targeted PostGIS rerun | Both marketplace tests failed with the same expectations and HTTP codes as the stabilized revision. |
| Mobile API tests | 38 passed, 0 failed. |
| Admin web build | TypeScript and Vite production build passed. |
| Patch formatting | `git diff --check` passed. |

Integration coverage includes the historical CSV-to-verified-record fixture, all customer pricing envelopes, disabled CSV submissions, authorization, provider error handling, selected-pin geocoding, seller review identity and concurrent decisions, property media privacy, map discovery, asking prices, favourites and enquiries. Production provider connectivity, live deployment configuration, browser UI behavior and production data were outside the verified results.

### PostgreSQL failures

Both failures were reproduced on the original revision. The seller bypass and placeholder-pin fixes are listed for Stage C review.

- `LegacyMarketplaceRequiresSellerApprovalAndFreshModerationAndHidesSuspendedSellers` receives HTTP 201 at the initial unapproved seller submission, where the test expects HTTP 403.
- `DraftsAreVersionedOwnedAndReviewedAndAskingPricesStayOutsideValuation` passes moderation, price history and public asking-price assertions before failing at the unresolved legacy pin. Moderation returns HTTP 200 where the test expects HTTP 409.
