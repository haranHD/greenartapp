# GreenArt Properties — Fresh Backend Implementation

**Status:** Valuation Vertical Slice Implemented & Offline-Tested (Live AI & Business Modules Pending)  
**Target Runtime:** ASP.NET Core 8.0 (`backend/Greenart.Api`)  
**Default Local Port:** `5039`

---

## 1. Architecture Summary

The fresh backend is a simple modular monolith inside `backend/Greenart.Api/`:

- **Configuration (`Configuration/`)**:
  - `EnvLoader.cs` loads the repository root `.env` before `WebApplication.CreateBuilder(args)` runs, without overwriting OS environment variables and without logging credentials.
  - `AppOptions.cs` binds `AiOptions`, `GoogleMapsOptions`, `AuthOptions`, and PostgreSQL connection settings (`DATABASE_URL` or `DB_HOST`/`DB_PORT`/`DB_NAME`/`DB_USER`/`DB_PASSWORD`). Only the currently selected AI provider's settings are validated.
- **Location & Context (`Services/Location/`)**:
  - `LocationService.cs`: Google Reverse Geocoding (`latlng`) resolving `FormattedAddress`, `Locality`, `Taluk`, `District`, `State`, `Country`, and `PostalCode` while preserving original pin coordinates and using `null` for missing boundaries.
  - `AreaContextService.cs`: Optional bounded Google Places (New) `places:searchNearby` lookup across 1 km, 5 km, and 10 km radii. Valuation proceeds smoothly even if optional area context is unavailable.
- **AI Providers (`Services/AI/`)**:
  - `IAiValuationProvider.cs`: Common `GenerateValuationAsync` contract, `AiProviderSelector` (reads `AI_PROVIDER` — `OpenAI` or `Claude`, never auto-selects or falls back between providers), and `AiValuationJsonNormalizer`.
  - `OpenAiValuationProvider.cs`: OpenAI Responses API (`/v1/responses`) with `web_search` tool, `store: false`, structured JSON schema (`strict: true`), `url_citation` extraction, and verification of `web_search_call` execution and completion status.
  - `ClaudeValuationProvider.cs`: Anthropic Messages API (`/v1/messages`) with `web_search_20250305` (`max_uses`), citation extraction, `stop_reason` checks, and HTTP-200 `web_search_tool_result_error` detection.
- **Valuation & Deterministic Math (`Services/Valuation/`, `Prompts/`)**:
  - `Prompts/LandValuationPrompt.txt` + `ValuationPromptService.cs`: Single shared dynamic master prompt.
  - `ValuationService.cs`: Coordinates-only orchestration, per-coordinate in-flight duplicate guard, independent category validation, and `PriceConverter`.
  - `PriceConverter.cs`: Exact decimal conversions (`1 cent = 435.6 sq.ft`, `1 acre = 100 cents`) and 12 standard property extent calculations (1 cent to 5 acres).
- **Database (`Data/GreenartDbContext.cs`)**:
  - Preserves existing PostgreSQL + PostGIS database without `EnsureCreated` or destructive migrations.
  - `VALUATION_STORAGE_ENABLED=false` (request-only valuation with `Cache-Control: no-store`).

---

## 2. Implemented Endpoints

| Method | Route | Auth | Purpose |
| :--- | :--- | :--- | :--- |
| `GET` | `/health`, `/api/v1/health` | Public | Service, database connectivity, and AI provider configuration status |
| `GET` | `/api/v1` | Public | API discovery |
| `POST` | `/api/v1/location/resolve` | Public | Resolve coordinates via Google Reverse Geocoding |
| `POST` | `/api/v1/estimates/area-market` | `ValuationAccessPolicy` (`Authorize` in Production; local testing allowed in Development) + `EstimatesRateLimit` | Mobile-compatible & extended AI land valuation |

---

## 3. Verification Status

### Implemented Functionality
- Full `Greenart.Api` project structure, Swagger/OpenAPI (`Bearer` auth), CORS, rate limiting, global exception middleware, `LocationService`, `AreaContextService`, `OpenAiValuationProvider`, `ClaudeValuationProvider`, `ValuationPromptService`, `PriceConverter`, and `ValuationService`.

### Offline-Tested Functionality
- Verified via `dotnet test backend/Greenart.sln` (`tests/backend/Greenart.Api.Tests`):
  - `PriceConverter` unit conversions and 12-extent calculations.
  - `AiOptions` / `AiProviderSelector` (unset provider does not auto-select; `OpenAI` and `Claude` select exclusively without requiring the inactive provider's key).
  - `OpenAiValuationProvider.ParseApiResponse` and `ClaudeValuationProvider.ParseApiResponse` (citations, structured JSON normalization, web-search execution checks, tool error handling).
  - `LocationService.ParseGeocodingResults` (Google Reverse Geocoding parsing and null-handling).
  - `ValuationService.BuildValidatedResponse` (independent category validation, rejection of invalid ranges/missing sources, mobile contract compatibility).

### Pending Live Verification & Remaining Business Modules
- **Live AI Valuation**: Not yet executed. Requires setting `AI_PROVIDER` (`OpenAI` or `Claude`), the corresponding API key and model ID in `.env`, and running a bounded live test request.
- **Remaining Business Modules (Phase 2+)**: Authentication (`/api/v1/auth/*`, `/api/v1/me`), property listings & marketplace (`/api/v1/properties/*`, `/api/v1/marketplace/*`), seller onboarding (`/api/v1/sellers/*`), favourites/enquiries/reports, and admin moderation (`/api/v1/admin/*`) are documented in `docs/API_COMPATIBILITY_REFERENCE.md` and remain to be restored against the preserved PostgreSQL database.

---

## 4. Local Startup Instructions

```bash
cd greenartapp
dotnet run --project backend/Greenart.Api/Greenart.Api.csproj
```

- Listens on `http://0.0.0.0:5039` (or `PORT` / `ASPNETCORE_URLS`).
- Swagger UI is available in `Development` at `http://localhost:5039/swagger`.
- Health check: `curl http://localhost:5039/health` or `curl http://localhost:5039/api/v1/health`.
