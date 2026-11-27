# GreenArt Tavily + Gemini land research pilot

## Scope and current status

The isolated .NET 8 command-line pilot starts with residential land at **Bhavani, Erode, Tamil Nadu**, using the user-supplied pin **11.4471, 77.6840**. Taluk is omitted because it was not supplied for this trial. The same query builder supports agricultural dry, agricultural wet, commercial and industrial land. Latitude and longitude stay in the evidence request and geographic validation. Locality, taluk when available, district and state are used for search queries. The production routes, frontend, configuration and database have no pilot integration.

Three approved query-only Tavily searches returned HTTP 200 and yielded 28 distinct URLs. The approved text-only Gemini probe returned HTTP 200 in 3.91 seconds using `gemini-3-flash-preview` with grounding disabled. It used 198 tokens. The combined stage has run offline with synthetic fixtures. Live extraction remains pending publisher permission and call approval.

## Stages

| Stage | Implementation | Live result |
| --- | --- | --- |
| A, Tavily only | One basic `POST /search` query for residential listings. Reports elapsed time, status, returned credit usage and discovery URLs. Raw excerpts stay in memory. | The initial pilot payload received HTTP 400 in 1.43 seconds. The query-only request received HTTP 200 in 1.94 seconds (Tavily reported 0.88 seconds) with 10 hits. Three were listing or classifieds discovery leads. One listing snippet paired an apparent asking amount and plot extent. None was independently verified. |
| B, Gemini only | One `generateContent` call asking for `{"ready":true}`. Reports provider status, served model, elapsed time and token usage. | HTTP 200 with 16 input, 5 output and 177 thinking tokens. |
| C, combined | One basic Tavily Extract batch for up to two exact approved URLs, followed by one ungrounded Gemini JSON extraction request when usable extracts are available. | Pending publisher permissions and approval. |

The CLI is standalone and uses DI and typed `HttpClient`. Tavily authenticates with a bearer header, uses basic depth and requests usage reporting. It caps results at five by default (configurable from one to ten), caps response size and uses cancellation and a configurable deadline. Automatic search parameters, generated answers and raw page content are disabled. HTTP 429 returns the available `Retry-After` and exits without a repeated call. The shared Gemini transport has its existing deadline and sends no Search grounding tool. [Tavily Search API](https://docs.tavily.com/documentation/api-reference/endpoint/search) · [Gemini GenerateContent](https://aistudio.google.com/api-reference/generate-content)

## Source rights and evidence checks

A Tavily hit is a discovery lead. An operator must verify page-level permission for automated extraction, third-party AI processing and commercial display of derived facts. The pilot forwards text only from exact granted HTTPS URLs returned by Extract. It emits usage, statuses and validated facts. Extracted text stays in memory. Provider-side data handling depends on each account and contract. [Tavily Extract API](https://docs.tavily.com/documentation/api-reference/endpoint/extract) · [Tavily Platform Terms](https://www.tavily.com/terms) · [Gemini API terms](https://aistudio.google.com/docs/terms)

External text is treated as untrusted. Gemini extracts structured JSON with source URL, advertised INR total, extent and original unit, listing date, category, location, supporting quotes, contradictions and confidence. .NET checks the quotes against the Tavily extract. It rejects unresolved area conflicts, update dates without a listing date, unit prices submitted as totals, category mismatches and coordinates outside the 1 km pilot radius. An observation needs a listing date within 90 days, locality and district support, and explicit source coordinates. Asking prices stay in the advertised-price series.

The existing evidence validator normalizes area. The pilot deduplicates using the existing URL and same-property checks, then uses the minimum, median and maximum of the accepted INR-per-cent rates. One source yields a low-confidence central indication and null range endpoints. Supported rates convert at 435.6 sq ft per cent and 100 cents per acre. Distinct pages can still carry syndicated observations, and a valid listing can be outdated even within the observation age window.

## Running the isolated executable

Set `TAVILY_API_KEY` in the current environment or the ignored repo-local `.env`. The working directory should be `greenartapp`. Existing Gemini model and key settings are reused. Environment settings override allowlisted entries loaded from `.env`. The CLI requires the explicit live flag and runs only the selected stage. These commands are for use after the corresponding paid-call approval.

```bash
dotnet run --project tools/Greenart.TavilyPilot -- search --allow-billable
dotnet run --project tools/Greenart.TavilyPilot -- gemini --allow-billable
dotnet run --project tools/Greenart.TavilyPilot -- combined --allow-billable --rights=/path/to/reviewed-grants.json
```

The default category is `Residential`. Other supported selections use `--category=AgriculturalDry`, `AgriculturalWet`, `Commercial` or `Industrial`. The optional HTTP settings are `Tavily__MaxResults` and `Tavily__TimeoutSeconds`. For stage C, the grant file is a JSON array of one or two exact approved URLs. Each record needs `url`, a `rightsReference` identifying the actual grant, and true values for `extractionAuthorized`, `processingAuthorized` and `displayAuthorized`. The command requires at least one usable grant before calling providers.

## Request-only search pilot

`POST /api/v1/estimates/area-market` runs live area research when `AreaValuation__TavilyPilotEnabled` and `AreaValuation__AuthorizedLiveResearch` are enabled. The endpoint resolves the administrative location from the selected mobile pin and searches for all five categories in one basic Tavily request. It sends permitted snippets in at most one ungrounded Gemini request. The response contains derived rates and citations with `Cache-Control: no-store`. Keep `AreaValuation__AuthorizedPersistence=false` for request-only operation.

Basic Tavily discovery runs with an empty source registry and does not use positive registry entries to limit aggregate discovery. It requests ordinary snippets with generated answers and raw page content disabled. An explicit `SearchAuthorized=false` rule on the root URL with `IncludeDescendants=true` excludes that host from discovery. Permission checks for Gemini processing and derived display apply to the retrieved snippets. The status is `NoPermittedMarketEvidence` if search returns results and none can be used under applicable terms.

Aggregate research accepts published resources on the official Indian Open Government Data portals without registry entries when the excerpt establishes the applicable Government Open Data License and supplies the provider, title and publication date for attribution. A publisher agreement already documented in configuration can also establish rights for its scope. Explicit source denials apply in either case. Tavily search results confer no third-party reuse rights. [Government Open Data License – India](https://www.meity.gov.in/static/uploads/2024/02/Gazette-Notification_OpenDataLicense_13.02.2017.pdf) · [Tavily third-party content rights](https://help.tavily.com/articles/4716869118-attribution-third-party-content-rights)

The Bhavani `live` CLI uses the same search and validation code with Extract disabled. The operator must approve the billable run before calling providers:

```bash
dotnet run --project tools/Greenart.TavilyPilot -- live --allow-billable
```

The residential run uses at most one basic Tavily Search and one ungrounded Gemini call, estimated at **US$0.02**. Gemini proposes one INR per-cent range per supported land category with source references. The backend validates locality, category, confidence, endpoint support and ordering and converts the range to square feet and acres. The request uses no listing coordinates or listing dates. One price point returns no range. Research responses contain derived rates and citations. [Tavily credit pricing](https://docs.tavily.com/documentation/api-credits) · [Gemini API terms](https://aistudio.google.com/docs/terms)

Before the aggregate discovery change, the Bhavani residential area-range run on 26 November 2026 returned Tavily HTTP 200 in 4.44 seconds and reported one search credit. Ten results were received. Zero matched active processing and display permissions, so the run returned `SourcePermissionsMissing` with an empty `ranges` array. Gemini was skipped.

## Cost and verification

Budget approximately **USD 0.02** for the combined residential pilot. This allows for one Tavily credit at USD 0.008 for the basic Extract batch, plus a Gemini estimate using 5,000 input tokens and the 2,400 output-token setting at USD 0.50 and USD 3.00 per million tokens, respectively. The pilot reports actual usage when provided. [Tavily credit pricing](https://docs.tavily.com/documentation/api-credits) · [Gemini 3 Flash Preview pricing](https://aistudio.google.com/docs/pricing#gemini-3-flash-preview)

**Offline verification.** The pilot fixtures cover the bounded Extract request, permission gates, HTTP 429, timeouts and cancellation, ungrounded Gemini JSON, unresolved extent conflicts, unsupported dates, duplicate claims and rate calculations.

## Development valuation preview

Run the isolated Debug API and the Expo development preview in separate terminals from `greenartapp`.

```bash
ASPNETCORE_ENVIRONMENT=Development AreaValuation__DevelopmentFixtures=true dotnet run --no-launch-profile --project backend/Greenart.Api
EXPO_PUBLIC_VALUATION_FIXTURES=1 npm run web --workspace=@greenart/mobile -- --localhost
```

The preview uses `POST /api/v1/estimates/area-market` on localhost port 5057 and renders the existing mobile valuation screen. The API substitutes synthetic HTTP responses for Tavily and Gemini and runs the existing evidence checks and conversions. The Bhavani fixture has a ₹12,50,000 asking price for five cents, yielding ₹2,50,000 per cent, ₹573.92 per square foot and ₹2,50,00,000 per acre. The rest of the categories are unavailable in this fixture. No database is registered in this host. Release API builds exclude the fixture host, and the mobile preview requires `__DEV__`. The normal mobile client rejects fixture-labelled responses.

The combined fixture produced one verified-by-source **synthetic advertised observation** and rejected an ungranted URL and a duplicate. Its synthetic central price was ₹500,000 per cent, ₹1,147.84 per sq ft and ₹50,000,000 per acre, with no low or high endpoint. A separate two-observation fixture verified range and median calculations. Nothing in these fixtures represents a Bhavani market price.

## Query-only finding

The successful request used the query `Residential land for sale in Bhavani Erode Tamil Nadu price per cent` as its only request field. This confirms that the key and basic endpoint can return useful leads. The earlier rejected payload had several optional fields, and the available error information does not isolate which field or combination caused the rejection. The returned snippets do not establish current listings or independent valuation evidence. Publisher text and source-derived listing values were not added to this report.

## Production recommendation

Keep the pilot isolated until the residential live stages establish API access, useful dated observations, and permission to process and display them. The first production decision should use the count of validated observations, source coverage and measured credits and tokens. Search volume or the presence of a Gemini answer alone cannot establish reliable numeric valuation.
