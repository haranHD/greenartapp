# GreenArt — API Compatibility & Database Preservation Reference

**Generated:** 30 November 2026  
**Purpose:** Preserves all existing API endpoint paths, HTTP methods, request/response contracts, authentication & role rules, database tables, and frontend dependencies prior to the clean backend reset.

---

## 1. Authentication, Authorization & Roles

- **JWT Bearer Authentication:** Issued via `/api/v1/auth/login`, `/api/v1/auth/google`, `/api/v1/auth/register/complete`, and rotated via `/api/v1/auth/refresh`.
- **Roles:**
  - `Customer` (`CustomerPolicy`): Standard buyer / mobile user.
  - `Seller`: Approved seller profile (`SellerApplications` / `SellerProfiles`) for creating/submitting property listings.
  - `Administrator` (`AdministratorPolicy`): Admin portal access (`X-Admin-Key` header or Administrator JWT role).
- **Rate Limiting Policies:** `EstimatesRateLimit`, `IntegrationsRateLimit`, `PropertyWriteRateLimit`, and auth endpoints.

---

## 2. Database Tables & Schema (PostgreSQL + PostGIS — Preserved)

The existing PostgreSQL + PostGIS database (`LandPriceDbContext`) and its data/volumes are **preserved intact**. Key tables:

| Group | Tables |
| :--- | :--- |
| **Users & Auth** | `Users`, `UserRefreshTokens`, `AuditEvents` |
| **Marketplace & Sellers** | `MarketplaceListings`, `SellerApplications`, `SellerProfiles`, `ListingEnquiries`, `ListingMedia`, `ListingMediaBlobs`, `ListingPriceChanges`, `ListingModerationChanges`, `ListingFavourites`, `ListingReports` |
| **Area & Market Research** | `AreaMarketLocations`, `AreaMarketResearch`, `PriceResearch`, `MarketResearchEvidence`, `BrokerMarketObservations` |
| **Land Records & Legacy** | `LandPriceRecords`, `SourceDocuments`, `HistoricalEstimates`, `HistoricalEstimateObservations`, `ImportBatches` |
| **Greenot Valuation** | `GreenotProperties`, `GreenotComparableProperties`, `GreenotEvidenceSources`, `GreenotPropertyEvidence`, `GreenotGuidelineValues`, `GreenotHistoricalRates`, `GreenotValuationRuns`, `GreenotBuildingValuations` |

---

## 3. API Endpoints Consumed by Frontend Applications

### A. System & Health
| Method | Endpoint | Auth | Consumers |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/v1` | Public | Discovery |
| `GET` | `/api/v1/health` | Public | Mobile, Admin |

### B. Authentication & Profile
| Method | Endpoint | Auth | Consumers |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/v1/auth/google` | Public | Mobile |
| `POST` | `/api/v1/auth/register/request-otp` | Public | Mobile |
| `POST` | `/api/v1/auth/register/verify-otp` | Public | Mobile |
| `POST` | `/api/v1/auth/register/complete` | Public | Mobile |
| `POST` | `/api/v1/auth/login` | Public | Mobile, Admin |
| `POST` | `/api/v1/auth/refresh` | Public | Mobile |
| `POST` | `/api/v1/auth/revoke` | Public | Mobile |
| `GET` | `/api/v1/me` | `[Authorize]` | Mobile |
| `PUT` | `/api/v1/me` | `[Authorize]` | Mobile |
| `POST` | `/api/v1/auth/change-password` | `[Authorize]` | Mobile |

### C. Valuation & Area Market Research (Primary Mobile Target)
| Method | Endpoint | Auth | Request / Response Contract |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/v1/estimates/area-market` | `CustomerPolicy` | **Req:** `{ latitude, longitude, category?, includeDiagnostics?, location?: { locality, district, state } }`<br>**Res:** `{ selectedLocation: { latitude, longitude }, locality, taluk, district, state, categories: AreaCategoryResult[5], isSynthetic?, landLens?: { guidelinePerSqFt, guidelinePerCent, classification, status, marketStatus } }` |
| `GET` | `/api/v1/localities/search?q=...` | Public | Mobile, Admin (Google Places autocomplete) |
| `GET` | `/api/v1/localities/details?placeId=...` | Public | Mobile (Coordinates & locality resolution) |
| `GET` | `/api/v1/localities/geocode?address=...` | Public | Mobile |
| `GET` | `/api/v1/reference/localities` | Public | Mobile, Admin |

> **Target Fresh Backend Valuation Pipeline:**  
> `Google Maps location` → `Tavily live web research` → `Gemini approximate land market analysis` → `JSON response parsing` → `Essential backend validation` → `Unit conversion (1 cent = 435.6 sq.ft, 1 acre = 100 cents)` → `Mobile application response`

### D. Properties & Marketplace
| Method | Endpoint | Auth | Consumers |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/v1/properties` | Public | Browse published properties |
| `GET` | `/api/v1/properties/map?latitude=...&longitude=...&radiusMeters=...` | Public | Mobile (`ValuationScreen` Nearby Property Asking Prices) |
| `GET` | `/api/v1/properties/{id}` | Public | Property detail |
| `POST` | `/api/v1/properties` | `[Authorize]` | Create draft listing |
| `PATCH` | `/api/v1/properties/{id}` | `[Authorize]` | Edit draft listing |
| `POST` | `/api/v1/properties/{id}/submit` | `[Authorize]` | Submit for moderation |
| `POST/GET/PATCH/DELETE` | `/api/v1/properties/{id}/media...` | `[Authorize]` / Public GET | Property photos & docs |
| `POST` | `/api/v1/properties/{id}/enquiries` | `[Authorize]` | Buyer enquiry |
| `POST/DELETE` | `/api/v1/properties/{id}/favourite` | `[Authorize]` | Favourites |
| `GET` | `/api/v1/users/me/favourites` | `[Authorize]` | User favourites |
| `POST` | `/api/v1/properties/{id}/reports` | `[Authorize]` | Report listing |
| `GET/PATCH` | `/api/v1/sellers/me/properties...` & `/enquiries...` | `[Authorize]` | Seller workspace |
| `GET/POST` | `/api/v1/sellers/me` | `[Authorize]` | Seller application |
| `GET/POST` | `/api/v1/marketplace/listings...` & `/enquiries/my` | Public / `[Authorize]` | Mobile legacy marketplace routes |

### E. Admin Portal Endpoints (`AdministratorPolicy`)
| Method | Endpoint | Purpose |
| :--- | :--- | :--- |
| `GET` | `/api/v1/admin/users` | User account management |
| `GET/POST/PATCH` | `/api/v1/admin/properties...` | Listing moderation, reports, enquiries |
| `GET/POST` | `/api/v1/admin/marketplace/listings/pending` & `/{id}/review` | Legacy listing moderation |
| `GET/POST` | `/api/v1/admin/sellers/applications...` | Seller onboarding approval |
| `GET/POST` | `/api/v1/admin/surveys...` | Broker survey verification |
| `GET/POST` | `/api/v1/admin/price-research/...` | Price research & broker review |
| `GET` | `/api/v1/land-records`, `/land-records/nearby`, `/coverage/summary`, `/providers`, `/ml/readiness` | Admin registry & health views |
| `GET/POST` | `/api/v1/integrations/landlens/...` | LandLens status & parcel/guideline proxy |

---

## 4. Shared Frontend Packages & Types

- `packages/shared-types/src/` (`landRecord.ts`, `enums.ts`, etc.) defines shared TypeScript interfaces used by both `apps/mobile` and `apps/admin-web`.
- Mobile client: `apps/mobile/src/services/api.ts` (expects `AREA_CATEGORIES = ['Residential', 'Commercial', 'AgriculturalDry', 'AgriculturalWet', 'Industrial']` on `/api/v1/estimates/area-market`).
- Admin client: `apps/admin-web/src/services/api.ts`.
