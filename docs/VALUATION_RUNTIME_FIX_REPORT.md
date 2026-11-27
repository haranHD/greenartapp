# GreenArt valuation runtime fix

## Findings

- The mobile confirmation action called `POST /api/v1/pricing/research` with `liveValuation: true`. The retired single-rate handler deliberately returned HTTP 200, `NoLiveMarketData`, a null price and `ValuationDisabled`. The mobile result screen translated that code into “Indicative Valuation Under Review” and supplied its own statutory-calibration explanation. The request never entered the area-market service, PostgreSQL lookup, worker or Gemini adapter. A provider failure did not cause the observed message.
- The nearby section received the statewide marketplace list from the app. It scored listings by label and approximate distance in degrees, then displayed the first four even if every listing scored zero. It never called the PostGIS map endpoint. This permitted the observed Bhavani listing under a Palani pin.
- `docs/LOCATION_ONLY_VALUATION_UI.md` was absent from the workspace. The mobile source, engine guide, project context, stabilization report and observed local responses were used to trace the behavior.

## Active flow

The app submits only latitude and longitude to authenticated `POST /api/v1/estimates/area-market`. The existing dependency injection registration resolves `AreaValuationService` and the authorized-source Gemini adapter. The endpoint checks the active account and coordinates. The service uses strict reverse geocoding for available labels and keeps the confirmed pin unchanged. It checks the permission gate, queries current snapshots, and queues missing categories when refresh, provider configuration, minimum call reservations and the administrator switch permit it.

The API gives distinct unavailable explanations for pending persistence permissions, missing administrative identity, disabled or paused refresh, missing provider configuration, zero budget, insufficient authorized sources, and failed evidence validation. Eligible cached categories remain available if refresh is paused. Queue activity uses the existing durable worker and PostGIS database. No CSV, hardcoded district rate, guideline multiplier or statewide listing enters valuation. Legacy single-rate consumers retain their previous contract.

The mobile client validates the returned pin, category set, asking evidence basis, numerical results and expiration. The screen renders five category rows, including partial availability and the category reports. It polls queued and running categories with backoff for up to six minutes. A queued category that becomes available during the request is marked as new research. Other available snapshots display as saved research. Transport errors, pending research and unavailable evidence have separate states. The established colors and layout components remain in use.

Nearby listing cards now use `GET /api/v1/properties/map` with the confirmed latitude and longitude. The route uses `AreaValuation__NearbyPropertyRadiusMeters` when omitted by the caller, defaulting to 1,000 m. Existing explicit-radius callers retain their behavior. PostGIS evaluates spheroid distance on rounded public property geography, after applying the existing public eligibility query. The mobile client requests four results, shows an empty state for an empty page and keeps errors separate. New calculations and location changes cancel prior requests and discard responses from superseded searches. Opening a card retrieves the currently eligible public listing detail.

## Sanitized local API exchange

With the permissions gate disabled, the authenticated in-process development test sent this request. The bearer credential is omitted.

```http
POST /api/v1/estimates/area-market
Content-Type: application/json

{"latitude":10.45,"longitude":77.5161}
```

Actual HTTP 200 response projected to location, status, central rate and limitation fields. The test used an unresolved geocoder fixture.

```json
{
  "selectedLocation": {"latitude": 10.45, "longitude": 77.5161},
  "locality": null,
  "taluk": null,
  "district": null,
  "state": null,
  "categories": [
    {"category":"Residential","status":"Unavailable","central":null,"limitation":"Persistent research permissions are pending."},
    {"category":"Commercial","status":"Unavailable","central":null,"limitation":"Persistent research permissions are pending."},
    {"category":"AgriculturalDry","status":"Unavailable","central":null,"limitation":"Persistent research permissions are pending."},
    {"category":"AgriculturalWet","status":"Unavailable","central":null,"limitation":"Persistent research permissions are pending."},
    {"category":"Industrial","status":"Unavailable","central":null,"limitation":"Persistent research permissions are pending."}
  ]
}
```

The PostGIS test enabled research only for its disposable fixture. A Bhavani residential miss invoked the mocked adapter once across competing workers, then returned `Available` from storage with `origin: "Cache"`, `perCent: 200000`, `perSqFt: 459.14` and `perAcre: 20000000`. These are fixture rates. A repeat at the same pin and a comparable nearby pin reused the stored snapshot. Further pins and a different administrative identity did not receive the rate. Simulated expiry triggered the worker. A provider timeout left the old snapshot in history, and subsequent successful research stored a second snapshot.

The HTTP map test returned the Bhavani fixture at `11.4471, 77.684`. Its Palani request at `10.45, 77.5161` and Chennai request at `13.0827, 80.2707` both returned HTTP 200 with empty `items` for that fixture. Other tests in the same workflow exercised publication, radius membership, favourites, enquiries, suspension and private data handling.

## Verification

| Check | Actual result |
| --- | --- |
| Backend unit tests | 276 passed |
| Backend integration on disposable PostgreSQL 16/PostGIS | 113 passed, 2 failed, 0 skipped |
| Known integration failures | Legacy seller auto-approval and approval of a placeholder listing pin. Both reproduced in the previous baseline audit. |
| Mobile API tests | 40 passed, including coordinate-only area requests, partial responses, expired or mismatched responses, and the spatial empty/error contract |
| TypeScript and Expo web export | Passed |
| Headless Chrome against the exported app and mocked API | Passed. Entered the Palani coordinates, checked both outgoing requests, and observed saved research, queued research, unavailable categories, fresh completion and the nearby empty state. |
| Schema and provider use | Existing migrations, including `AddAreaMarketValuation`, applied successfully to disposable databases. No paid provider calls or deployment. |

## Files changed for this runtime fix

- Mobile flow and contracts in `apps/mobile/App.tsx`, `apps/mobile/src/screens/ValuationScreen.tsx`, and `apps/mobile/src/services/api.ts`.
- Backend availability and map radius in `backend/Greenart.Api/Pricing/AreaValuationService.cs` and `backend/Greenart.Api/Marketplace/PropertyEndpoints.cs`.
- Regression cases in `apps/mobile/src/__tests__/areaValuation.test.ts`, `tests/backend/Greenart.Tests.Integration/AreaValuationTests.cs` and `PropertyWorkflowHttpTests.cs`.
- This report and updates to the engine handoff guide.

## Live status

Live numerical valuation remains unavailable with the inspected workspace configuration. The workspace identifies `gemini-3-flash-preview`; the adapter can override the configured model. The inspected feature configuration does not authorize persistence or enable refresh and budgets. The automated runs used mocked research and disabled live credentials. Production connectivity and migrations, account access to the actual deployed model, provider and source permissions, and qualifying authorized evidence for Palani remain unverified. These conditions must be resolved before numerical results can be reported as live. The two known marketplace issues remain outside this runtime fix.
