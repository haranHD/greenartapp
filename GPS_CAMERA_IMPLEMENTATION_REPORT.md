# Landzo GPS Camera implementation report

15 December 2026 · GreenArt Properties

**Release status — physical Android and staging verification pending.** The optional native Sell Land workflow saves a private draft, obtains a live fix, previews evidence and uploads only on Use Photo. The existing property moderation process controls publication. A GPS reading is a device report and cannot establish ownership, title or authenticity.

## Requirement status

“Completed and Verified” refers to the specific automated or source checks below. Hardware and deployed services have separate entries.

| Request | Status | Evidence or remaining work |
| --- | --- | --- |
| 1. Existing stack and reuse | Completed and Verified | SDK 57, existing API, EF, PostGIS database, location service, property service and admin app compile. |
| 2. Optional placement and gallery | Completed and Verified | Sell Land has both native actions. The gallery test confirms ordinary media routing without GPS fields. No new navigation. |
| 3. Camera layout | Completed and Verified | Mocked React Native Web render shows camera and preview controls. |
| 3–4. Live camera, flash, lens switching, device permissions, service interruption and timeout | Implemented but Not Verified | Physical device checks below. Unsupported lenses may return a mount error. Flash capability varies by device. |
| 4–5. Foreground permission logic, freshness, accuracy, timestamp, mock signal and fallback | Completed and Verified | Mock provider tests and API fixture. Missing mock information stays unknown. |
| 5. Live locality, district, state and formatted address | Implemented but Not Verified | Existing server reverse geocoder is used. No live Google request in tests. |
| 6. Original and permanent private watermark | Completed and Verified | JPEG decoding, stamping, separate original and stamped bytes tested with a synthetic image. |
| 6. Real sensor quality, script rendering and orientation | Implemented but Not Verified | Check representative devices, local place names and rotated images. |
| 7. Configurable checks, distance, mismatch and review flags | Completed and Verified | Existing Haversine calculation yielded about 222 m. Mismatch and reported mock signals flag review. No pin update. |
| 8. Preview, retake, progress and failure | Completed and Verified | Mocked second capture, preview and failed upload checked. |
| 8. Native upload, draft continuity and recovery | Implemented but Not Verified | Requires authenticated APK against staging. |
| 9. Ownership, content, persistence, duplicate handling and file access | Completed and Verified | Controller tests with EF in-memory, real JPEG codec and mocked authorization provider. |
| 9. HTTP middleware, production storage role and concurrent retries | Implemented but Not Verified | Exercise deployed authentication and transactions in staging. |
| 10. Additive migration, keys, indexes and RLS | Completed and Verified | Applied in isolated PostgreSQL 16 with PostGIS and synthetic baseline. No production changes. |
| 11. Admin evidence, actions, comments and history | Completed and Verified | Mock UI exercises all four actions. Backend tests record four reviews and leave listing in Draft. |
| 11. Live map and real authorized image downloads | Implemented but Not Verified | Existing GoogleMapsExplorer and protected object URL client wired. Mock UI uses local files. |
| 12. Privacy separation and disclosure | Completed and Verified | Public route receives a clean re-encode. Original and stamp use protected routes. Public privacy HTML updated. |
| 13. Preservation | Completed and Verified | Reviewed changed paths and ran existing regression checks. No updates to valuation, navigation, payments, Title Vault, authentication, maps or publication logic. |
| 14. Automated tests and regression script | Completed and Verified | Results below. |
| 15. Physical APK checklist | Completed and Verified | Checklist provided below. |
| 15. Physical run and native screenshots | Pending | No physical device tested. |
| 16. Report, sample images, mocked screenshots and build instructions | Completed and Verified | This report and docs/gps. |

## UI and watermark examples

Synthetic test images only. No customer photo, GPS sensor, real property or physical device was used. The mobile screenshots render the actual component with simulated camera, permissions, GPS, network and inset providers. The admin browser fixture exercises the actual evidence component with mocked responses and test styling.

<img src="docs/gps/camera.png" alt="Mock GPS camera" width="300"> <img src="docs/gps/preview.png" alt="Mock mismatch preview after retake" width="300">

[Original test JPEG](docs/gps/original.jpg) · [Server-stamped JPEG](docs/gps/watermarked.jpg)

![Mock admin review and four history entries](docs/gps/admin.png)

## API, storage and validation

All routes are under `/api/v1/properties/{listingId}/gps`.

| Method and suffix | Purpose |
| --- | --- |
| GET /settings | Authenticated customer receives capture thresholds |
| POST /preview | Owner sends JSON fix for server distance, address and stamp lines. No image sent or saved. |
| POST at base | Owner submits multipart file and metadata JSON. Existing approved-seller media service attaches the clean image and returns media ID and version. |
| GET at base | Administrator receives active evidence with review history |
| GET /{id}/original or /{id}/watermarked | Owner or active administrator receives a private JPEG with no-store caching |
| POST /{id}/reviews | Administrator appends Accepted, Replacement, Flagged or Rejected with optional comments |

Configure the API with `GpsCamera__Preferred=20`, `GpsCamera__Maximum=50`, `GpsCamera__Seconds=15` and `GpsCamera__Tolerance=100`. Distances and accuracy are metres. The 15-second limit applies at shutter time. The backend also allows up to one hour for upload and 60 seconds of future clock skew. Acquisition times out after 30 seconds without a usable fix. The preview uses server-provided text over the local image. Upload resolves the address again, so the canonical text can change if the provider response changes.

Migration `database/migrations/009_gps_evidence.sql` adds gps_evidence and append-only application reviews in gps_review. Evidence holds the capture UUID, owner, listing, media link, location and pin snapshot, timestamps, offset, quality, distance, mock signal, digest and two private bytea images. The newest review supplies current status, reviewer, comments and review time. Before review, status derives from mismatch and mock signals. Removing media detaches the record and preserves private bytes and history for audit. Define a retention period before rollout. The unique active listing/hash index and capture primary key prevent duplicate attachments. A relational transaction commits the ordinary media change and private evidence together.

RLS is enabled with public access revoked. Verify the trusted API role can read and write both tables in staging, especially if migrations run under a separate owner. Use a verified backup and explicit authorization before any production migration. No production migration, deployment or APK build was performed.

## Verification

- `bash scripts/run-project-tests.sh --all` exited 0. Isolated migrations passed, backend 117 passed, mobile 78 passed, mobile TypeScript passed and admin TypeScript/Vite build passed. Logs in `local-artifacts/project-verification/20261215T221312+0530-vZy1hmuR`.
- After camera lifecycle changes and adding the gallery test, `bash scripts/run-project-tests.sh --mobile` exited 0 with 79 passed and TypeScript clean. Logs in `local-artifacts/project-verification/20261215T221632+0530-9HmE9kPp`.
- `node scripts/testing/gps-ui.cjs` passed camera, preview and admin checks. The initial preview screenshot caught an incomplete second capture. The mock now signals readiness asynchronously and asserts that the second preview displays the mismatch. The corrected camera and preview checks passed. To regenerate fixtures set GPS_FIXTURE_DIR to the absolute docs/gps path during backend tests, then run the UI script with Chrome installed.
- Initial sandbox PostgreSQL socket denial required a permitted isolated run. The synthetic baseline lacked seller_applications needed by migration 008. Added the missing test keys and corrected an admin TypeScript name collision before the successful run.

## APK and physical verification

From the repository root use the Node version in .nvmrc, run `npm ci`, then `cd apps/mobile` and `npx eas-cli build --platform android --profile preview`. Use the existing EAS project, staging API configuration and authorized signing credentials. The preview profile produces an APK. Install on a physical Android device. A native rebuild is required for expo-camera.

- [ ] Sign in as an approved seller. Enter property details, pin, gallery photo and document. Open GPS Camera and verify Back preserves the form.
- [ ] Deny each permission separately, retry via settings, disable device location and check the timeout. Check no background tracking.
- [ ] Outdoors compare the real coordinates, age and accuracy. Check poor fixes block capture, flash and switching where available.
- [ ] Capture portrait and landscape. Check orientation, readability, local date, time zone, ID, picture detail and unavailable-address behavior.
- [ ] Capture near the pin and beyond tolerance. Check distance, warning, Retake and unchanged property pin.
- [ ] Use Photo. Check progress, interrupt connectivity, reconnect and retry. Confirm one attachment, intact fields and no automatic publication.
- [ ] Submit through normal review. Compare downloaded original and embedded watermark after reopening offline. Verify map, comments, all decisions, history and unchanged legal and publication status.
- [ ] Test another seller, signed-out access and the approved public photo. Check private files are inaccessible and GPS metadata is absent from the public copy.

## Limitations

The native camera requires valid draft fields. Opening it can save edits even if the seller cancels. Published listings require the saved pin and follow existing re-review rules on attachment. The camera is native-only. Gallery remains available on web. The API accepts normalized JPEGs up to 10 MB and 24 megapixels, minimum side 320 px and width at most three times height. Unsupported EXIF rotations are rejected. The original is byte-preserved. Derived copies use JPEG quality 95. A client can fabricate sensor data or submit an old JPEG with false timestamps. Mock signals, server receipt and distance are review aids only. Replacement requests are review records and do not send notifications or change listing status.

## Modified files

- Dockerfile
- GPS_CAMERA_IMPLEMENTATION_REPORT.md
- apps/admin-web/src/components/GpsReview.tsx
- apps/admin-web/src/components/ListingModerationView.tsx
- apps/admin-web/src/services/api.ts
- apps/mobile/app.json
- apps/mobile/package.json
- apps/mobile/public/privacy.html
- apps/mobile/src/__tests__/gpsPhoto.test.ts
- apps/mobile/src/components/GpsCamera.tsx
- apps/mobile/src/components/SellLandFlowView.tsx
- apps/mobile/src/services/gpsPhoto.ts
- backend/Greenart.Api/Controllers/GpsController.cs
- backend/Greenart.Api/Data/GreenartDbContext.cs
- backend/Greenart.Api/Greenart.Api.csproj
- backend/Greenart.Api/Models/GpsEvidence.cs
- backend/Greenart.Api/Services/Properties/GpsImage.cs
- backend/Greenart.Api/Services/Properties/PropertyService.cs
- database/migrations/009_gps_evidence.sql
- docs/gps/admin.png
- docs/gps/camera.png
- docs/gps/lines.json
- docs/gps/original.jpg
- docs/gps/preview.png
- docs/gps/watermarked.jpg
- package-lock.json
- scripts/testing/check-migrations.sql
- scripts/testing/database-baseline.sql
- scripts/testing/gps-ui.cjs
- tests/backend/Greenart.Api.Tests/GpsTests.cs
- tests/backend/Greenart.Api.Tests/PropertyServiceTests.cs
