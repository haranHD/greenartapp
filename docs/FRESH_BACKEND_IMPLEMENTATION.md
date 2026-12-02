# GreenArt Properties — Fresh Backend Implementation

**Status:** Core Authentication & Valuation Vertical Slice Implemented & Offline-Tested  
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
| `POST` | `/api/v1/auth/register/request-otp` | Public (`AuthRateLimit`) | Generate & email 6-digit registration OTP |
| `POST` | `/api/v1/auth/register/verify-otp` | Public (`AuthRateLimit`) | Verify 6-digit OTP (5-attempt cap) & issue setup token |
| `POST` | `/api/v1/auth/register/complete` | Public (`AuthRateLimit`) | Complete registration (`Customer` role enforced) & issue JWT/refresh tokens |
| `POST` | `/api/v1/auth/login` | Public (`AuthRateLimit`) | Email/username + PBKDF2 password login |
| `POST` | `/api/v1/auth/google` | Public (`AuthRateLimit`) | Google ID token login (`iss`, `aud`, `exp`, `email_verified` validated) |
| `POST` | `/api/v1/auth/refresh` | Public | Concurrent-safe refresh token rotation |
| `POST` | `/api/v1/auth/revoke` | Public | Logout / refresh token revocation |
| `POST` | `/api/v1/auth/forgot-password` | Public (`AuthRateLimit`) | Request 6-digit password reset OTP |
| `POST` | `/api/v1/auth/reset-password` | Public (`AuthRateLimit`) | Verify reset OTP, update password & revoke active refresh tokens |
| `GET`, `PUT` | `/api/v1/me` | `CustomerPolicy` | View & update authenticated user's profile |
| `POST` | `/api/v1/auth/change-password` | `CustomerPolicy` | Change password & revoke active refresh tokens |
| `POST` | `/api/v1/location/resolve` | Public | Resolve coordinates via Google Reverse Geocoding |
| `POST` | `/api/v1/estimates/area-market` | `ValuationAccessPolicy` + `EstimatesRateLimit` | Mobile-compatible & extended AI land valuation |
| `GET` | `/api/v1/sellers/me` | `CustomerPolicy` | Retrieve authenticated customer's seller status & latest application |
| `POST`, `PATCH` | `/api/v1/sellers/apply`, `/api/v1/sellers/me/application` | `CustomerPolicy` | Submit or update & resubmit seller onboarding application |
| `GET`, `PATCH` | `/api/v1/admin/sellers/applications`, `/api/v1/admin/sellers/applications/{id}` | `AdministratorPolicy` | List, inspect, and review seller applications (`NeedsInformation`, `Approved`, `Rejected`) |
| `PATCH` | `/api/v1/admin/sellers/{id}/suspend`, `/api/v1/admin/sellers/{id}/reinstate` | `AdministratorPolicy` | Suspend or reinstate verified sellers |
| `GET` | `/api/v1/properties`, `/api/v1/properties/map`, `/api/v1/properties/{id}` | Public (`AllowAnonymous`) | Browse, map-search, and view approved active listings |
| `POST`, `PATCH` | `/api/v1/properties`, `/api/v1/properties/{id}`, `/api/v1/properties/{id}/submit` | `CustomerPolicy` (Verified Seller) | Create/update property drafts and submit for admin review |
| `POST`, `GET`, `PATCH`, `DELETE` | `/api/v1/properties/{id}/media`, `.../media/{mediaId}` | `CustomerPolicy` / Public (Photos on active listings) / `AdministratorPolicy` | Upload, reorder, delete, and retrieve property photos & private verification documents |
| `GET`, `PATCH` | `/api/v1/sellers/me/properties`, `.../sale-status` | `CustomerPolicy` (Verified Seller) | List seller's properties and update sale status (`Available`, `Sold`, `Unpublished`, `Archived`) |
| `GET`, `PATCH` | `/api/v1/admin/properties`, `.../pending`, `.../{id}`, `.../{id}/moderation` | `AdministratorPolicy` | Moderate properties (`Active`, `NeedsChanges`, `Rejected`, `Suspended`) with audit trail |
| `POST`, `DELETE`, `GET` | `/api/v1/properties/{id}/favourite`, `/api/v1/users/me/favourites` | `CustomerPolicy` | Save, remove, and list customer favourite properties |
| `POST`, `GET`, `PATCH` | `/api/v1/properties/{id}/enquiries`, `/api/v1/users/me/enquiries`, `/api/v1/sellers/me/enquiries`, `/api/v1/admin/properties/enquiries` | `CustomerPolicy` / `AdministratorPolicy` | Submit buyer enquiries and manage enquiry lifecycle (`Submitted`, `Contacted`, `Closed`, `Spam`) |
| `GET`, `PATCH` | `/api/v1/admin/dashboard`, `/api/v1/admin/users`, `/api/v1/admin/users/{id}/status`, `/api/v1/admin/audit` | `AdministratorPolicy` | Admin operations overview KPIs, user account moderation, and unified audit log |

---

## 3. Verification Status

### Implemented Functionality
- Full `Greenart.Api` project structure, Swagger/OpenAPI (`Bearer` auth), CORS, rate limiting, global exception middleware, `LocationService`, `AreaContextService`, `OpenAiValuationProvider`, `ClaudeValuationProvider`, `ValuationPromptService`, `PriceConverter`, and `ValuationService`.
- **Phases 1–5 Marketplace & Admin Operations:** `SellerService`, `PropertyService`, `MarketplaceInteractionService`, and `AdminOperationsService` wired to preserved PostgreSQL/PostGIS tables, synchronized with `apps/mobile` and `apps/admin-web`.

### Automated & Live Verification Results
- **Backend Unit Tests (`dotnet test backend/Greenart.sln --no-restore`):** Passed `25/25` (`tests/backend/Greenart.Api.Tests`, including `AdminOperationsServiceTests`).
- **Mobile TypeScript & Unit Tests (`npx tsc --noEmit && npm test` in `apps/mobile`):** `0` TypeScript errors, `44/44` unit tests passed.
- **Admin Web Production Build (`npm run build` in `apps/admin-web`):** `tsc && vite build` succeeded cleanly.
- **Controlled Live PostgreSQL E2E Verification (`http://localhost:5039`):** Passed end-to-end across isolated test identities covering `/health`, seller application (`NeedsInformation` -> resubmit -> `Approved`), property draft + JPEG photo + private PDF document upload, submission visibility rules, admin moderation (`Active`, `Suspended`), public/restricted media access checks, buyer favourites & enquiries, seller & admin enquiry updates, seller suspend/reinstate, user account disable/reactivate, `/api/v1/admin/dashboard`, and `/api/v1/admin/audit` (with isolated test records cleaned up afterwards).

### Pending Live Verification
- **Live AI Valuation:** Pending OpenAI billing activation by the project owner. Do not execute paid AI requests until billing is enabled.

---

## 4. Local Startup Instructions

```bash
cd greenartapp
dotnet run --project backend/Greenart.Api/Greenart.Api.csproj
```

- Listens on `http://0.0.0.0:5039` (or `PORT` / `ASPNETCORE_URLS`).
- Swagger UI is available in `Development` at `http://localhost:5039/swagger`.
- Health check: `curl http://localhost:5039/health` or `curl http://localhost:5039/api/v1/health`.
