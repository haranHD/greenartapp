# Valuation cache and Maps credentials

The database and test observations below record the initial cache implementation. See the [valuation history and monthly refresh handover](VALUATION_HISTORY_AND_REFRESH.md) for the current migration sequence and freshness defaults. The Maps credential instructions remain applicable.

## Cause and read-only database findings

The local API runs in Development. Its root environment selects Claude and `ClaudeNative` with `VALUATION_STORAGE_ENABLED=false`. The PostgreSQL connection is supplied by existing .NET user secrets. Read-only inspection connected to PostgreSQL 16.15 on local `greenart_db` and confirmed `transaction_read_only=on`.

The prior valuation service never queried or wrote PostgreSQL. Native mode had a shared in-process cache that expired after 30 minutes and was cleared at capacity or restart. The key rounded coordinates to four decimal places and appended separate industrial and category values. The backend accepted refresh and diagnostics flags that bypassed this cache. The current mobile screen wrapper dropped the refresh argument, so the button alone does not explain the reported variation. Slightly different search and map pins could fall in different coordinate cells. Tavily mode bypassed this cache on every request. The old same-process in-flight guard rejected the second request with 409 and offered no cross-instance coordination. Neither implementation used the customer ID for its cache key. Re-running the research workflow can yield different evidence and prices. Source and local settings show these miss paths. There is no request trace establishing which path produced the client’s specific observations.

| Existing table | Rows | Relevance |
| --- | ---: | --- |
| `area_market_locations` | 0 | Legacy location IDs, coordinates and locality hierarchy |
| `area_market_research` | 0 | Legacy category, central/low/high rates, evidence JSON, model, methodology and research/expiry fields. Every associated count was zero. |
| `market_research_evidence` | 0 | Legacy evidence records |
| `historical_estimates` and `historical_estimate_observations` | 0 each | Separate historical estimate workflow |
| `price_research` | 4 | Legacy workflow. Four rows have a research JSON field. Zero have populated low/high price columns, approval dates or validity timestamps. |
| `land_price_records` | 13 | Land records. Separate from current AI valuation results. |
| `marketplace_listings` | 2 | Marketplace records. Separate from AI valuation results. |

There was no `valuation_cache` table. The active EF model mapped none of the legacy pricing/valuation tables. The existing schema held legacy research artifacts, but no evidence shows persistence or reuse of results from the current AI valuation endpoint. The new additive table leaves historical workflows and rows intact.

## Cache behavior

The existing endpoint requires a valid token and an active account, and the existing valuation rate limits run before the service handles a request. No listing/export endpoint or force-refresh route was added. A legacy `refresh` flag has no effect. Customer error bodies exclude provider diagnostics and upstream text.

With storage enabled and permitted, an EF query checks PostgreSQL before reverse geocoding, Tavily or Claude. The key uses the selected pin's four-decimal latitude and longitude cell, the effective industrial-category option and the methodology version. A provider/model and source-policy fingerprint partitions incompatible data. Tavily always researches all supported categories. Other category values do not affect the generator. Customer identity, diagnostics, and locality hint strings are excluded. The live generator uses the original pin and existing location hints. Its result is shareable only when geocoding confirms the locality, district and state without relying on unverified hints.

Coordinates are rounded to the nearest 0.0001° on each axis. Near Tamil Nadu this allows about 11 m per axis and a maximum diagonal of about 16 m within a cell. A pin near a cell edge can miss even when another pin is closer. Search and map inputs share when they select the same cell and effective category inputs. Different cells remain distinct. Cached replies echo the current request pin for mobile compatibility while the row retains the pin used for research.

| Setting | Default | Behavior |
| --- | --- | --- |
| `VALUATION_STORAGE_ENABLED` | `false` | Enables the PostgreSQL path after the schema and data rights are approved. Tavily also requires explicit retention permission for eligible commercial scopes and licensed context sources. |
| `VALUATION_CACHE_TTL_HOURS` | `24` | Fresh lifetime. Allowed range is 1–168 hours. |
| `VALUATION_CACHE_MAX_AGE_HOURS` | `72` | Maximum age from the original write for fallback after a failed refresh. Allowed range is 1–720 hours, with a floor equal to the effective TTL. |

For a miss, PostgreSQL takes a transaction-scoped advisory lock derived from the key and rechecks the row. Waiters can cancel while waiting. Once research begins, the operation can finish after the initiating client disconnects. A timeout or process shutdown releases coordination. The primary key permits one current snapshot per key. Available rates, evidence counts, scope, confidence and original research date are stored atomically together, with the provider, model, version, and a valuation ID. Positional inputs and verified location labels are retained only under the deployment's approved data policy. Research payloads, listing extracts, input hints, provider diagnostics and credentials are excluded. Live-only commentary, comparison details and source links are omitted from the stored response. A source grant that requires display or retention of specific attribution must be reviewed before enabling storage for that source.

Expired entries refresh on demand. If refresh fails, a client that supports the `OlderResearch` label can receive eligible previous evidence-backed prices within the maximum age. For insufficient or unsuccessful research, a 30-second retry delay prevents a burst of sequential paid attempts. Failed results do not become prices and do not replace a useful snapshot. A PostgreSQL failure returns a service-unavailable response rather than starting uncoordinated paid research. The mobile app labels older research, displays the original date and comparable counts, and uses the stored server market rates in its existing calculator.

## Database rollout

1. Review `database/migrations/001_valuation_cache.sql` with the database owner. It creates one table and its constraints. It makes no changes to existing tables or rows.
2. Apply and verify it in staging using a schema owner. Give the API role `SELECT`, `INSERT`, and `UPDATE` on `public.valuation_cache`. Keep access to the table private. Application startup does not apply this SQL.
3. Confirm authorization to retain the derived valuation and location fields, including any applicable Google Maps terms and the configured research providers' source terms. Set per-source `AllowDerivedValuationStorage=true` only for documented Tavily grants that permit this snapshot, response and retention policy. Check attribution and deletion requirements. Use a database-owner retention procedure for expired rows and old cache namespaces. Cache validity controls what the API can serve, and does not delete database records.
4. Set `VALUATION_STORAGE_ENABLED=true` after staging verification and agree the freshness values with the client. Deploy the updated mobile client for labelled stale fallback. For the current local application, the migration and enablement are pending approval. [Google Geocoding data storage policy](https://developers.google.com/maps/documentation/geocoding/policies)

## Google Cloud Console setup and rotation

1. In the correct billed Google Cloud project, open **APIs & Services → Library** and enable only services the deployment uses. Open **APIs & Services → Credentials → Create credentials → API key**, then open each key's settings and save both application and API restrictions.
2. **Backend**. Create an **IP addresses** key restricted to the backend's real static outbound IPs or CIDR ranges. Under **Restrict key**, select **Geocoding API** and **Places API (New)** for the current backend calls. Store the replacement in the server environment as `GOOGLE_MAPS_API_KEY`. Keep it out of mobile and admin build variables. Use fixed egress if the hosting provider supplies dynamic outbound IPs.
3. **Admin and mobile web**. Create separate **Websites** keys with the actual HTTPS deployment origins as referrers, restricted to **Maps JavaScript API**. Add only the exact local test origins when required. Set `VITE_GOOGLE_MAPS_WEB_KEY` in the admin build and `EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY` in the mobile web build. The Maps components only use map and geometry functions, so a browser key does not need the server's geocoding or Places API access.
4. **Native mobile**. The current native map uses a WebView and falls back to Leaflet. If Google basemaps are required in that WebView, create a separate **Websites** key for Maps JavaScript API and set `EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY` in its EAS environment. Verify the actual referrer emitted on Android and iOS and authorize only the project-controlled WebView origin. The code supplies `https://greenartproperties.com` as its base URL. Native SDK keys are only needed if native SDKs are introduced. For Android, use **Android apps**, package `group.greenart.mobile`, and the SHA-1 of the actual signing certificate for the build channel, plus **Maps SDK for Android**. For iOS, use **iOS apps**, bundle ID `group.greenart.mobile`, plus **Maps SDK for iOS**. Do not feed those SDK keys into the WebView. [Google Maps key restriction guidance](https://developers.google.com/maps/api-security-best-practices)
5. Deploy and verify locality search, reverse geocoding and maps with the replacements. Check restrictions and API usage on the Credentials and Maps metrics pages. Rebuild and replace old releases and build artifacts. Rotate the previously exposed shared key only after the replacement paths work. Verify the signing and OAuth configurations separately. Public OAuth client IDs were preserved.

The shared key was present in tracked mobile map components, Expo/EAS configuration, old frontend bundles and former public local env variables. Historical backend settings and the geocoding report also contained Maps credentials. No credential was revoked, and Git history was not rewritten. The local distribution directories now contain the verified new builds. The previous local bundles were moved to the permission-restricted verification directory. Do not redeploy historical bundles. The Anthropic, Tavily, database, signing and mail credentials remain server-side.

## Verification

The migration and cache integration checks use an isolated PostgreSQL 16 instance and mocked Tavily and Claude traffic. To run the integration test, apply the migration to a loopback database named `greenart_cache_test_*`, set `GREENART_TEST_CACHE_CONNECTION` for that database, and run `dotnet test backend/Greenart.sln`. Use a fresh test database for the deterministic fixture pins. The normal application database was inspected read-only. No paid requests were made.

| Check | Previous baseline | Final |
| --- | --- | --- |
| Backend build and Release publish | Passed | Passed |
| Backend tests | 90 passed | 91 passed, including the isolated PostgreSQL cache case |
| Mobile TypeScript and tests | Passed, 53 tests | Passed, 54 tests |
| Expo web export and admin TypeScript/Vite build | Passed | Passed |
| Frontend confidential-key scan | Shared server Maps key in both bundles | No matches in 17 mobile web files and five admin files |
| Cache migration, authenticated endpoint and backend restart | Active workflow had no persistence | Migration applied twice on isolated PostgreSQL. Two authenticated users received identical saved content, also after restart. Anonymous and suspended users received 401 and 403. The sixth request within a minute received 429. |

The PostgreSQL integration fixture saw one advisory-lock waiter, six mocked Tavily HTTP calls and one mocked Claude call for the initial research. Concurrent and repeated hits added zero calls. A separate coordinate cell ran six more Tavily calls and one Claude call. Failed and successful refreshes were controlled by the test clock and verified that a previous evidence-backed record survived failure. The fixture retained an ₹80,000 per cent rate and two usable comparables across hits. The restart smoke used no provider credentials. The current working tree scan found only a synthetic provider-key fixture among tracked credential-shaped values.

### Files changed for this fix

- Backend configuration, DI, valuation authorization/controller, request and response DTOs, valuation orchestration, PostgreSQL EF mapping/entity, and source-permission checks.
- Additive SQL migration and a PostgreSQL integration case in the existing Tavily fixture suite.
- Mobile request/response handling, valuation screen, map variants, Expo/EAS configuration, and mobile fixture tests. Admin Maps configuration and both environment templates.
- README and this report. The earlier uncommitted cleanup work was preserved.

### Remaining production blockers

Approve and apply the cache migration to the target database before enabling it. Confirm retention and attribution grants, configure and test the replacement Maps credentials, and rotate the shared key after cutover. Native device and authenticated production deployment smoke checks remain open. The previous dependency-advisory and Docker limitations are recorded in the [cleanup audit](CODEBASE_CLEANUP_REPORT.md).
