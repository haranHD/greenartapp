# Valuation history and monthly refresh

## Current database status

Before schema activation on 9 December 2026, read-only inspection confirmed that local `greenart_db` has neither `valuation_cache` nor `valuation_snapshots`. Legacy counts were unchanged from the prior inspection. There are zero rows in `area_market_research`, four in `price_research`, 13 in `land_price_records`, and two in `marketplace_listings`. The [activation record](#local-schema-activation) documents the approved schema change. See [local storage enablement](#local-storage-enablement) for the current setting.

## Database-first pricing and historical retention

Authenticated customers with active accounts and available rate-limit capacity reach the existing valuation service. The PostgreSQL path looks up the canonical key before reverse geocoding or provider traffic. A valid hit returns the stored rates and original research date and records a database hit. A miss uses the existing approved provider, evidence validation, and price calculations. A supported result becomes an immutable snapshot and updates the current reference in one transaction.

The key still uses four-decimal coordinate cells, about 11 m per axis in Tamil Nadu, plus pricing configuration and methodology. Search selections and map pins in the same cell reuse a valuation. Near a cell boundary, two nearby pins can still fall into different cells. The matching tolerance was left unchanged and the key excludes customer identity.

| PostgreSQL object | Purpose |
| --- | --- |
| `valuation_cache` | Existing per-key current reference, validity and due timestamps, retry protection, cache-hit count |
| `valuation_snapshots` | One immutable timestamped record per successful research run. Keeps the existing validated JSON response, coordinates and location labels, category low/central/high rates in all supported units, confidence, comparable counts, evidence scope and type, research date, provider/model, methodology version, and permitted policy provenance. |
| `valuation_category_history` | Analytical projection of supported category prices. Its record kind is always `AiAssistedMarketEstimate`. The evidence type separately distinguishes advertised asks, verified-transaction evidence, mixed evidence and indicative ranges. Legacy transaction and asking-price records stay in their original tables. |
| `valuation_current_categories` | Exactly one latest supported snapshot reference per canonical key and category. If a later run cannot support a category, the older supported reference remains visible with its own research date and freshness. The public API continues to report unsupported categories using the existing evidence policy. |
| `valuation_research_attempts` | Durable scheduled reservations and completed outcomes, with estimated cost, AI and Tavily activity, and reported token totals |

Migration 002 copies each existing valid cache response and ID into the snapshot table, validates the current foreign key, and removes the redundant payload copy from the cache row within the same transaction. Subsequent refreshes append to the snapshot table. The application role needs only SELECT and INSERT on this table, and the refresh path has no history UPDATE or DELETE. No raw excerpts, customer credentials, user IDs, or private research payloads are stored in the archive. Tavily snapshots can include reviewed attribution text and the published terms path without retaining original listing URLs or content. Existing snapshots backfilled from migration 001 retain the provenance available at the time.

## Monthly refresh and budget

The worker polls for rolling due locations once per minute in each enabled process, ordered by cache-hit count, then by oldest due date. A successful run advances the due date relative to that run. The worker uses the same per-location PostgreSQL transaction lock as customer misses. Once the lock is held, it rechecks the snapshot and due date before reserving a job. A separate reservation transaction serializes cross-instance budget decisions and commits before the worker can dispatch provider research. A unique location/due pair prevents retries of the same scheduled job, including after a crash. A five-minute reservation window protects concurrent slots if a worker dies. A customer can independently request an expired valuation through the existing rate-limited on-demand path.

| Setting | Default |
| --- | --- |
| `VALUATION_STORAGE_ENABLED` | `false` until the migrations and retention approval |
| `VALUATION_CACHE_TTL_HOURS` | 720 hours (30 days) |
| `VALUATION_CACHE_MAX_AGE_HOURS` | 1440 hours (60 days from original research) |
| `VALUATION_REFRESH_ENABLED` | `false` |
| `VALUATION_REFRESH_INTERVAL_DAYS` | 30 days from the last successful research |
| `VALUATION_REFRESH_MAX_JOBS_PER_DAY` | 10 scheduled jobs per UTC day |
| `VALUATION_REFRESH_MAX_JOBS_PER_MONTH` | 300 scheduled jobs per UTC calendar month |
| `VALUATION_REFRESH_MAX_CONCURRENCY` | 1 across backend instances sharing PostgreSQL |
| `VALUATION_REFRESH_MONTHLY_BUDGET_USD` and `VALUATION_REFRESH_ESTIMATED_JOB_USD` | Both zero. Positive, approved values are required for reservations. |

The daily and monthly job limits are enforced at reservation. The spending gate compares the estimated cost of the next job to the remaining estimated allocation. It reserves at least the configured job amount and accounts for higher estimates reported after completion. Unknown or interrupted jobs retain their reservations. These spending estimates do not cap the provider invoice. The automatic allocation covers scheduled jobs. Current on-demand rate limits continue to apply independently. The dashboard reports database hits, researched locations, refresh outcomes, reported provider and token counts, and estimated remaining refresh budget.

A failed refresh leaves all historical snapshots and the current reference intact, records the failure, and does not automatically retry the same scheduled job. Customers who support the older-research label can see the previous evidence-backed prices within the configured maximum age. Their dates and comparable counts remain intact. After that bound the API returns no stale price. The existing mobile calculator still uses the backend rate.

## Administrator view

**Market Intelligence → Valuation Database** displays PostgreSQL-backed totals, filtered current category prices, evidence and confidence, refresh status, and paginated price history. The API uses the existing active administrator policy. It has no export or paid refresh action. Monthly and yearly change use the central rate per cent from the closest earlier comparable observation to the calendar target. They match canonical key, category, evidence type and scope. The comparison windows are ±15 days for monthly and ±45 days for yearly, and the UI leaves missing comparisons blank.

## Rollout

1. Obtain the database owner's authorization for the exact target and take a verified PostgreSQL backup. Apply `database/migrations/001_valuation_cache.sql` followed by `002_valuation_history.sql` in staging first. If migration 001 is already present, use migration 002. Stop any older cache writers before applying migration 002 or switch them off with the feature flag. Existing snapshots retain their original expiration and new successful snapshots use the configured lifetime.
2. Confirm the dataset's intended retention and display rights, including geocoding data and any Tavily scopes. A short-lived cache grant does not imply permission to keep historical snapshots. Review legacy rows before backfill. For Tavily, enable derived storage only on documented permitted scopes. No scheduled job removes archival prices. Any required expiry or removal under a source agreement needs a separate approved retention procedure.
3. Grant the API role schema usage, SELECT/INSERT/UPDATE on `valuation_cache` and `valuation_research_attempts`, SELECT/INSERT on `valuation_snapshots`, and SELECT on both valuation views. Keep the snapshot table owner separate from the API role. Confirm grants and endpoint operation with the deployed role.
4. Set `VALUATION_STORAGE_ENABLED=true` after approval and verify the database-first workflow in staging. Keep `VALUATION_REFRESH_ENABLED=false` until recurring consumption and the estimated allocation are approved. Apply the separate Maps credentials and rotate the previously exposed key after cutover. [Maps key setup and rotation](VALUATION_CACHE_AND_CREDENTIALS.md#google-cloud-console-setup-and-rotation)

## Verification

The migrations, storage, history and provider counts were verified with mocked research on an isolated PostgreSQL 16 instance. Applying migration 002 twice to an isolated copy of the earlier cache preserved both original IDs and both payloads. The controlled clock verified freshness at day 29, scheduled refresh after day 30, stale protection after failure, and rejection beyond 60 days. Two competing scheduled calls produced one new snapshot and one set of mocked calls. The test also checked the daily and monthly job limits, estimated budget, previous history retention, and monthly/yearly comparison calculations.

| Check | Result |
| --- | --- |
| Backend | 91 tests passed, including the expanded real PostgreSQL integration case. Release publish passed. |
| Mobile | TypeScript passed, 54 tests passed and Expo web export passed |
| Admin | TypeScript and Vite production build passed |
| Frontend scan | Five admin files and 17 mobile web files scanned, with no confidential key matches |

The fixture recorded six mocked Tavily requests and one mocked Claude workflow for the first location. Concurrent, repeated and still-fresh hits added zero. Across misses, scheduled and on-demand refreshes, and failure/partial-support cases, the expanded fixture made 41 mocked Tavily requests and seven mocked Claude workflows. It preserved the successive dry-land rates of ₹80,000, ₹100,000 and ₹120,000 per cent, calculated +25% monthly and +20% yearly comparisons, and kept the latest dry-land category reference when a later snapshot only supported residential prices.

The published API, using a restricted isolated database role and no provider keys, served identical cached prices to two active users and after a restart. An active administrator retrieved three dry-land versions. Anonymous and customer requests to the admin endpoint were denied, a suspended account could not load a cached valuation, and the sixth valuation request in one minute returned HTTP 429.

The active AI prompt and numerical methodology were preserved. Normal database storage and automatic refresh remain disabled pending rollout. No paid AI calls were made. Native device and live production checks remain open.


## Local schema activation

On 9 December 2026, both approved SQL migrations committed on `greenart_db` at loopback port 5432. A private PostgreSQL custom archive was created at `local-artifacts/activation-backup-2026-12-09/greenart_db.dump` and restored into a separate PostgreSQL instance. All 25 original tables matched the source counts after restore and retained those counts after migration. They included 12 users, 2 marketplace listings and 13 land records. The backup directory is excluded from Git. Keep the archive private because it contains application data.

The database now has three valuation tables and two views listed above. All nine indexes and 13 constraints were verified. The current local role is PostgreSQL superuser and has the required access. A least-privilege runtime role remains a deployment prerequisite. The archive has zero snapshots, current rows and research attempts. The new views also return zero rows.

The latest local API started on `http://127.0.0.1:5039`. Health reported a connected PostgreSQL database. The actual administrator list and history endpoints returned HTTP 200 and empty data, with zero counts and usage metrics. Anonymous access was denied. Headless Chrome rendered Market Intelligence → Valuation Database against the actual API and showed the correct zero-value metrics and empty state. The browser test supplied a temporary in-memory session for bootstrap. The valuation requests used the real administrator policy and database. The mobile valuation endpoint returned HTTP 401 for an anonymous request and HTTP 400 for invalid authenticated coordinates before dispatching research. A separate PostgreSQL test run passed all 91 backend tests with mocked providers. Mobile TypeScript, all 54 mobile tests, and the admin production build passed.

The local configuration contains a 720-hour TTL, 1440-hour maximum age, 30-day refresh interval, daily cap of 10, monthly cap of 300, and concurrency cap of one. Both `VALUATION_STORAGE_ENABLED` and `VALUATION_REFRESH_ENABLED` remain false. API keys and provider settings were preserved. No synthetic prices were inserted into the normal database and no paid requests were sent.

The active Claude Native path uses Google geocoding to verify locality, district, state and available taluk. The snapshot persists those derived labels along with the valuation. An applicable grant allowing those fields to be retained in the historical dataset has not been documented. The source retention and reuse approval is required before turning on storage. Recurring provider consumption also still needs its own budget approval. [Google Geocoding API storage policy](https://developers.google.com/maps/documentation/geocoding/policies)


## Local storage enablement

After the user's retention confirmation, the local `.env` was updated to `VALUATION_STORAGE_ENABLED=true` and the API restarted on loopback port 5039. Automatic refresh remains disabled. The API health check reported PostgreSQL connected, and the administrator valuation endpoints returned HTTP 200 with zero current valuations and zero historical snapshots. The first eligible successful valuation will therefore be the first live insert. No paid research was dispatched to force a write.
