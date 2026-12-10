# GreenArt product completion report

10 December 2026

## Executive summary

The existing seller workspace now supports opening drafts, managing private attachments, correcting a submission and tracking its review. The admin property queue uses database-backed search, filters, pagination and a submission detail dialog. The new App Version Management module stores an independent policy for Android and iOS. Expo remains on SDK 57. The implementation uses the existing branding, authentication, marketplace and valuation architecture.

The PostgreSQL acceptance checks used isolated fixture databases restored from schema only. The live database and valuation flags were outside the test scope. Release announcements, signed builds and store releases remain pending.

## Requirement status

| Requirement | Classification | Evidence |
| --- | --- | --- |
| Shared mobile inputs and buttons, narrow seller layout and navigation state | Completed and verified | A 390 px mobile web viewport showed full-width stacked 48 px inputs with 11 px corners, a 50 px submit button, focus feedback and no horizontal overflow. Draft text survived leaving and returning to Sell Land. |
| Mobile keyboard avoidance, hardware Back, camera and safe areas on Android and iOS | Implemented but not verified | The seller form uses platform keyboard insets and the existing safe-area provider. Signed-device checks are pending. |
| Admin dashboard and responsive navigation | Completed and verified | Headless Chrome signed in with an isolated administrator, loaded the database dashboard, collapsed the desktop sidebar and opened the narrow-screen menu. |
| Property management and approval | Completed and verified | PostgreSQL HTTP checks covered search, review and publication filters, pagination, concurrent approvals and audit history. Chrome verified search, empty results, attachments and a correction decision. |
| Existing admin modules and data | Completed and verified | Chrome navigated Customer Management, Seller Verification, Document Review, Land Records, Valuation Database, Valuation Rules and Settings. The corresponding data-backed views returned HTTP 200 from the isolated API. Seller approval and the Title Vault PDF review workflow were exercised. Other mutation actions retain their prior baseline coverage. |
| Seller uploads, draft edits, applicant feedback and resubmission | Completed and verified | Chrome verified that a new property photo and PDF reached the admin queue and that a seller could open the reviewer feedback, retain an edit while switching tabs and resubmit. |
| Eligibility, private files and audit trail | Completed and verified | Pending, rejected, unpublished, suspended and materially edited listings left public results. Duplicate approval returned HTTP 409 and created a single approval history entry. The seller and administrator could download the fixture PDF. A different user and an anonymous request received HTTP 403. |
| Version policies and rollout controls | Completed and verified | Isolated PostgreSQL and Chrome verified authorization, Android policy saving, policy activation controls, per-platform settings, validation, effective date, rollback and disable. |
| Installed native build comparison and native update UI | Implemented but not verified | Mobile unit tests verified Android and segmented iOS build comparisons, optional and mandatory decisions, unavailable and invalid policies, and store URL validation. Signed device execution and store handoffs remain pending. |
| Valuation data, snapshots and refresh | Completed and verified | The PostgreSQL backend regression suite passed with mocked valuation providers. Live retention and operational flags are documented in the existing deployment notes. |
| Apply the additive migration to the application database | Pending | Migration 004 ran on isolated fixture databases. The deployment checklist covers target, backup and runtime permissions. |
| Store release and policy activation | Pending | Store availability and release authorization are prerequisites for activation. |

## Completed improvements

- The seller form uses GreenArt’s existing spacing, color and typography. It includes explicit property coordinates, inline validation, a photo and private-document requirement, and visible review feedback. Standard active listing controls cover unpublishing, republishing and marking as sold.
- Listing Moderation uses live API data for filters, pagination and detail. Administrators can preview photos, download private documents, review the seller and attachment information, request corrections, reject, approve and publish, or suspend publication. Existing Title Vault review supports individual document decisions.
- A published property with material edits leaves the marketplace for another review. Public eligibility continues to require an approved listing, available sale status and an active approved seller. An administrator decision records its actor, date and applicable reason. The PostgreSQL revision condition and history constraint protect concurrent decisions.
- Version policies store platform, latest release, native build bounds, update copy, mode, store link, enabled state, effective time, timestamp, updater and revision. The admin can disable an announcement or save a corrected policy. Enabling a policy requires store availability confirmation.
- The mobile app checks the installed native build at startup and at roughly 15-minute intervals while active, including when returning to the foreground after the interval. A mandatory screen also checks on foreground return and offers a manual retry. The app keeps a validated policy and optional dismissal in memory, and resumes access if the policy cannot be fetched. The browser uses its regular web delivery path. [Expo Application API](https://docs.expo.dev/versions/latest/sdk/application/)

## API and schema changes

| Endpoint | Change |
| --- | --- |
| `GET /api/v1/admin/properties` | Added server-side `q` and `saleStatus` filters using the existing status and pagination parameters. |
| `PATCH /api/v1/admin/properties/{id}/moderation` | Uses the existing endpoint with validated transitions, owner exclusion, reasons and optimistic concurrency. |
| `PATCH /api/v1/properties/{id}` | Mobile uses the existing update endpoint with `savePrivately` to prepare material changes and attachments before resubmission. Existing callers retain automatic review of eligible published edits. |
| `POST /api/v1/properties/{id}/submit` | Requires a property photo and private verification document. |
| `/api/v1/properties/{id}/media` | Existing upload, reorder, delete and file routes enforce lifecycle and authorization rules. Public photos respect the same publication eligibility as the listing. |
| `GET /api/v1/sellers/me/properties/{id}` | Reused for the seller editor and returns the existing property details with the seller relationship field for round-trip edits. |
| `GET /api/v1/app-versions/{platform}` | Returns only the enabled, effective policy for the requested platform. Returns `policy: null` before activation or after disable. Uses `Cache-Control: no-store`. |
| `GET /api/v1/admin/app-versions` | Lists saved platform policies for active authorized administrators. |
| `PUT /api/v1/admin/app-versions/{platform}` | Validates and saves a policy with release confirmation and revision checks. |

[Migration 004](database/migrations/004_app_version_policies.sql) adds `public.app_version_policies` with a platform primary key, allowed platform and mode constraints, a positive revision, a foreign key to the updater and a disabled default. It revokes public access and seeds no policies. The existing property tables support the listing changes. Isolated PostgreSQL confirmed three check constraints, the updater foreign key, the primary key and restricted privileges. The final fixture database held one disabled Android row and no iOS row.

## Workflow evidence

**Property.** On an isolated PostgreSQL backend, an approved seller created a draft, attached a fixture photo and PDF and submitted it. Anonymous reads and customer moderation were denied as applicable. The admin requested corrections and rejected a subsequent submission. Both reasons appeared on the owner API. After another submission, simultaneous approvals yielded one HTTP 200 and one HTTP 409. One approval appeared in history. Approval exposed the public property and its photo. Seller unpublication, material edits and administrator suspension each removed it again. The suspended owner could not republish directly. Chrome then exercised the admin correction dialog, mobile edits with retained form state, resubmission and fresh photo/PDF upload. The reviewed submission and the new submission both appeared in the live fixture admin queue.

**Version policy.** With no row, the public response returned no policy. An unconfirmed release, out-of-range builds and a non-store URL were rejected. A future policy stayed inactive. Optional and mandatory policies were returned after their effective time. A stale revision returned HTTP 409. An administrator lowered the announced build and then disabled it. The other platform stayed independent. Browser checks saved a disabled Android draft in the administrator UI. Test builds and links were fixture values.

## Automated tests and builds

| Check | Result |
| --- | --- |
| .NET automated tests, fresh isolated PostgreSQL and mocked research | 93 passed, 0 failed |
| Mobile automated tests | 59 passed, 0 failed |
| Mobile TypeScript | Passed |
| Expo Doctor | 21 of 21 checks passed |
| Expo web export | Passed |
| Android and iOS Hermes bundle export | Passed |
| Admin TypeScript and Vite production build | Passed |
| PostgreSQL application acceptance | Property lifecycle and version policy checks passed |
| Chrome integration | Sign-in, mock geocoding and map selection, marketplace, Title Vault PDF workflow, admin navigation and database dashboard, policy saving, property search, error/retry recovery, seller resubmission and fresh listing uploads passed. |

Local evidence is available in the workspace.

- [PostgreSQL acceptance](local-artifacts/product-completion-2026-12-09/api-results.log)
- [Backend tests](local-artifacts/product-completion-2026-12-09/backend-final-tests.log) · [Mobile tests](local-artifacts/product-completion-2026-12-09/mobile-tests.log) · [Expo Doctor](local-artifacts/product-completion-2026-12-09/expo-doctor.log)
- [Expo exports](local-artifacts/product-completion-2026-12-09/mobile-export-current.log) · [Admin build](local-artifacts/product-completion-2026-12-09/admin-build.log)
- Browser evidence across successive checks. [Baseline workflows](local-artifacts/product-completion-2026-12-09/browser.log) · [Seller corrections and state retention](local-artifacts/product-completion-2026-12-09/browser-seller.log) · [Fresh uploads](local-artifacts/product-completion-2026-12-09/browser-final.log) · [Admin data and recovery](local-artifacts/product-completion-2026-12-09/browser-admin-recovery.log) · [Mobile form measurements](local-artifacts/product-completion-2026-12-09/mobile-seller-dimensions.json)

## Screenshots

Chrome captured these views against the isolated API. The screens contain fixture data.

- Mobile seller form at 390 px. [Before](local-artifacts/product-completion-2026-12-09/screenshots/mobile-seller-before.png) · [After](local-artifacts/product-completion-2026-12-09/screenshots/mobile-seller-after.png)

- [Admin dashboard](local-artifacts/product-completion-2026-12-09/screenshots/admin-dashboard.png)
- [Admin property queue](local-artifacts/product-completion-2026-12-09/screenshots/admin-property-queue.png)
- [Admin review dialog](local-artifacts/product-completion-2026-12-09/screenshots/admin-property-review.png)
- [App Version Management](local-artifacts/product-completion-2026-12-09/screenshots/admin-version-policy.png)
- [Narrow admin navigation](local-artifacts/product-completion-2026-12-09/screenshots/admin-narrow-navigation.png)
- [Mobile seller review feedback](local-artifacts/product-completion-2026-12-09/screenshots/mobile-seller-workspace.png)

## Modified files

| Area | Files |
| --- | --- |
| Mobile app | `apps/mobile/App.tsx`, `apps/mobile/src/components/AppText.tsx`, `apps/mobile/src/components/ScreenButton.tsx`, `apps/mobile/src/components/SellLandFlowView.tsx`, `apps/mobile/src/components/AppUpdateGate.tsx`, `apps/mobile/src/services/api.ts`, `apps/mobile/src/services/appUpdates.ts`, `apps/mobile/src/__tests__/appUpdates.test.ts` |
| Admin | `apps/admin-web/src/App.tsx`, `apps/admin-web/src/components/ListingModerationView.tsx`, `apps/admin-web/src/components/AppVersionManagementView.tsx`, `apps/admin-web/src/components/operationalForms.css`, `apps/admin-web/src/services/api.ts` |
| Backend and migration | `backend/Greenart.Api/Contracts/Requests/PropertyRequests.cs`, `backend/Greenart.Api/Contracts/Responses/PropertyResponses.cs`, `backend/Greenart.Api/Controllers/AdminPropertiesController.cs`, `backend/Greenart.Api/Controllers/AppVersionPoliciesController.cs`, `backend/Greenart.Api/Data/GreenartDbContext.cs`, `backend/Greenart.Api/Models/AppVersionPolicy.cs`, `backend/Greenart.Api/Services/Properties/PropertyService.cs`, `tests/backend/Greenart.Api.Tests/AppVersionPoliciesTests.cs`, `database/migrations/004_app_version_policies.sql` |
| Shared types and dependency | `packages/shared-types/src/appVersion.ts`, `packages/shared-types/src/index.ts`, `packages/shared-types/src/marketplace.ts`, `apps/mobile/package.json`, `package-lock.json` with SDK-compatible `expo-application 57.0.3` |

## Deployment prerequisites and limitations

1. Confirm the database target and backup. Apply migration 004 using the authorized schema role, then verify that the backend database role has the required `SELECT`, `INSERT` and `UPDATE` privileges on `public.app_version_policies`. Leave announcements disabled during rollout.
2. Use internal Android and iOS signed builds to verify native build detection, optional dismissal, mandatory blocking and recovery on policy rollback or API loss. Also verify opening the store, device keyboard behavior, safe areas, Back handling, camera and document picking. Chrome and Hermes exports cover browser execution and JavaScript bundling. Native execution requires devices.
3. The existing status `PendingReview` covers the review queue. Approve and publish occurs as one operation. Listing attachments support review as part of the property decision. Title Vault provides the existing individual document decision flow. Document workflow review does not establish legal ownership or clear title.
4. For Android, increment the native build number, build a signed AAB, publish it through Play Console and confirm it is available to the intended users before enabling the policy. Follow the corresponding distribution steps in App Store Connect for iOS. Android uses the official store link. Play Core in-app updates would require a separate native integration and Play-distributed verification, so the current Expo release uses the standard store handoff. [Expo versioning guide](https://docs.expo.dev/build-reference/app-versions/) · [Google Play in-app updates](https://developer.android.com/guide/playcore/in-app-updates)
5. Earlier local valuation activation and source-permission decisions remain separate from this release. Follow the existing valuation retention and refresh documentation before changing production flags or recurring budgets. [Valuation history and refresh](docs/VALUATION_HISTORY_AND_REFRESH.md)

**Recommended next step** — Rehearse migration 004 in the deployment environment with announcements disabled, then run the signed-device checks on internal distribution before authorizing any store rollout or mandatory policy.
