# Project Context — Greenart Properties: Land Market Rate Analyst

## Current product direction

GreenArt will continue development in the original `greenartapp` monorepo. The separate rebuild has been discontinued. The first release covers Tamil Nadu and has three modules: Land Valuation, Properties, and Sell. PAN-India expansion follows a separate review.

- **Land Valuation.** The new area-market API accepts one selected map pin and returns five category-specific availability states. PostgreSQL/PostGIS supplies eligible saved results. Missing categories can queue authorized-source Gemini research, with monthly refresh and historical retention. Persistence and paid research require provider and source permission confirmation and remain disabled by default. Historical registry records and CSV imports stay outside active valuation.
- **Properties.** Publish administrator-reviewed listings from approved sellers. Display seller asking prices as advertised prices. The selected property pin can be used for nearby listing discovery independently of device GPS.
- **Sell.** Administrator approval grants seller access. Each listing requires its own review before publication. Legal title verification follows a separate process.
- **Development ownership.** Codex covers backend, data, security, contracts and functional integration. Gemini covers visual design and presentation. Further backend work follows the reviewed roadmap.

The sections below describe prior plans and terminology. Use the area valuation guide and stabilization report for current behavior and priorities.

[Backend audit and stabilization](BACKEND_AUDIT_AND_STABILIZATION.md)

[Area market valuation](INTELLIGENT_LAND_VALUATION_ENGINE.md)

## 1. Executive Summary
- **Client Organization:** Greenart Properties
- **Product Title:** Greenart Properties — Land Market Rate Analyst
- **Branded Domain Choice:** `greenart.group` (Domain registration and commercial deployment are on hold pending client-owned business email setup and milestone payment release).
- **Core Mission:** Provide a high-integrity, data-driven mobile and web platform that enables property seekers, investors, and administrators to evaluate realistic market rates for land parcels in India, initiating with a strictly controlled pilot in Coimbatore, Tamil Nadu.

---

## 2. Target Users & Personas

### 2.1 Customer / Property Seeker (Mobile App: React Native / Expo)
- **Profile:** Individuals, landowners, or real estate investors looking to estimate land prices in target regions regardless of their current physical location (e.g., a buyer residing in Chennai or Bengaluru evaluating land plots in Coimbatore or Pollachi).
- **Primary Needs:**
  - Fast, intuitive map-based location selection (explicit target coordinate selection, independent of device GPS).
  - Clear indicative price range (e.g., in ₹/Cent and ₹/Sq.Ft) backed by verified or documented comparable evidence within a 1,000-meter radius.
  - Transparent disclosure of sample size, date ranges, and source categories.
  - Immediate, honest feedback ("Insufficient Data") when local data is sparse or unverified.
  - Access to downloadable or viewable valuation summary reports.

### 2.2 System Administrator / Data Reviewer (Admin Web App: React + Vite)
- **Profile:** Greenart Properties market analysts and administrators managing geographic datasets and valuation integrity.
- **Primary Needs:**
  - Structured management of land price records across all classifications (residential, agricultural, commercial, industrial).
  - Strict classification and verification workflow (marking records as unverified, verified, or archived).
  - Batch data ingestion (CSV / Excel imports) with row-level validation and error reporting.
  - Data freshness monitoring and audit trail inspection.

---

## 3. Technology Stack Summary

| Layer | Technology | Rationale & Boundaries |
| :--- | :--- | :--- |
| **Mobile App** | React Native, Expo, TypeScript | Native iOS & Android capabilities; standalone mobile client communicating solely via REST API. |
| **Admin Web App** | React, Vite, TypeScript | Fast back-office dashboard; decoupled from mobile codebase and isolated from direct DB access. |
| **Backend API** | ASP.NET Core Web API (.NET 8), C# | Enterprise Clean Architecture; robust spatial support via NetTopologySuite; high performance. |
| **Database** | PostgreSQL 16+ with PostGIS 3.4+ | Industry standard for meter-accurate spatial queries, geographic indexing (`GIST`), and spatial geometry. |
| **Shared Packages** | TypeScript (`shared-types`, `contracts`) | Monorepo package sharing DTO shapes and enums between mobile and admin-web. |

---

## 4. Fundamental Business Principles & Constraints

1. **Strict Category Separation:**
   - Official Government Guideline Value
   - Verified Registered Transaction Price
   - Advertised Asking Price
   - Client- / Broker-Supplied Research Record
   - System-Calculated Indicative Estimate
   *No category may ever be substituted or misrepresented as another.*
2. **Transparent Estimation:**
   - Rule-based statistical calculation (Median + Interquartile Range) rather than opaque black-box machine learning models.
   - Refusal to estimate when comparable evidence is inadequate.
3. **No Financial or Commercial Premature Action:**
   - Zero spend incurred before commercial agreements, email setup, and payment completion.
   - Domain `greenart.group` to be acquired under client ownership only after client business email is provided.

