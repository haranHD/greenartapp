# GreenArt codebase cleanup and security audit

9 December 2026

## Starting point and restore record

The working tree was clean at `5d8b3e4848664d09d8d2ff998361de56852cced1`. That existing commit is the local restore point. The commit hash, initial Git status and 259-path tracked tree are recorded in `/tmp/greenart-cleanup-5d8b3e4/` alongside the verification logs and build artifacts. The restore record contains path names and commit metadata. The local environment file was excluded from the restore record. Git history, remote configuration, and database records were left intact.

The previous README described retired projects, routes and test totals. The API was already consolidated under `Greenart.Api`, with separate mobile and admin clients. The baseline confirmed working builds and automated tests and exposed a pre-existing Swagger generation failure.

## Scope and disposition

| Area reviewed | Findings and disposition |
| --- | --- |
| API startup, controllers, contracts, authorization, services, models, configuration, persistence and middleware | **Safe to clean** Google geocoding request logging and an extra blank line. **Must preserve** route and DTO definitions, entity mappings, authorization policies, the valuation prompt, research providers and numerical logic. |
| Mobile entry point, screens, components, hooks, services, platform-specific maps, assets, Expo/EAS configuration and scripts | **Safe to clean** 11 unused React Native imports identified by the workspace TypeScript compiler. **Requires dependency verification** unreferenced-looking mock listings, dormant state or props, standalone illustrations and assets. **Must preserve** Metro platform resolution, font licences and the development valuation preview. |
| Admin React app, dashboard views, API client, browser session handling, Vite configuration and styles | **Safe to clean** the default network bind setting. The development server now defaults to loopback. **Must preserve** cookie refresh, CSRF header, role checks, Vite production output and dashboard UI. |
| Shared packages, npm workspace manifests and lockfile, API and test NuGet references | **Requires dependency verification** packages resolved through Expo, build-time tooling and shared types. The mobile test runner resolves esbuild from the workspace rather than declaring it directly. Preserve the dependency tree pending a coordinated remediation and install check. |
| Build and deployment files, database SQL, docs, test suites and development artifacts | **Safe to clean** Docker build context, Git ignore rules and outdated root onboarding. **Requires developer approval** confirm the provenance and distribution rights for the land-record CSV before changing how it is distributed, retire superseded runbooks after checking their consumers, and coordinate credential rotation and framework upgrades. |

No files or dependencies were removed. No duplicated implementation was consolidated. Similar mobile and admin networking, map, formatting and authentication code has different runtime or contract assumptions and was retained.

## Changes

- `.gitignore` now covers environment variants, Vite cache, compressed SQL dumps, and root-level directories for local artifacts, private upload staging, and research exports. Example env files, the npm lockfile and SQL source remain visible to Git. There were no application-level ignore files.
- `.dockerignore` narrows the build context to API files and shared build settings and excludes local environment files, signing material, generated outputs and private staging directories. `Dockerfile` copies the API and shared build settings explicitly.
- `backend/Greenart.Api/Program.cs`, `Services/Location/LocalityService.cs` and `Services/Location/LocationService.cs` avoid logging geocoding request URLs that include server keys and location inputs. Service-level warnings retain HTTP status, timeouts or exception type.
- `apps/admin-web/vite.config.ts` defaults the development server to loopback. Deliberate LAN use can pass Vite's `--host` flag on a trusted network.
- `apps/mobile/App.tsx`, `DocumentVaultView.tsx`, `PlotDetailModal.tsx`, `PlotMarketplaceView.tsx`, `SellLandFlowView.tsx`, `ClientPortalScreen.tsx` and `LocationExplorerScreen.tsx` remove unused imports. Final mobile and admin web JS bundles matched their respective baseline bundles byte for byte.
- `README.md` now documents the actual architecture, setup, database handling, required and optional settings, build and test commands, deployment preparation and limitations.

## Security and production findings

| Priority | Finding and action |
| --- | --- |
| Release blocker | **A key configured for server geocoding is present in both web bundles.** Local backend Maps/geocoding values matched the bundled value. Current tracked Maps literals occur in `apps/mobile/app.json`, `apps/mobile/eas.json` and both `NativeInteractiveMap` platform variants. Historical Maps literals also appear in `backend/Greenart.Api/appsettings*.json` and `docs/GEOCODING_INTEGRATION_REPORT.md`. Cloud restrictions and key activity could not be verified from the checkout. Rotate exposed keys after deploying separate restricted browser, native and server credentials. Check past API logs and build caches for exposure. |
| Release blocker | `npm audit` reported **53 affected package entries** across the workspace tree, comprising 2 critical, 14 high, 30 moderate and 7 low. The critical entries were `cross-spawn` and `tar`. Vite and esbuild advisories affect development tooling. Expo and React Native also pull affected packages, including XML parsing dependencies. Some lockfile fixes can be assessed in-range, while npm proposes major Expo, React Native and Vite upgrades for other findings. Run targeted updates with clean installs and web/native regression checks before release. [cross-spawn advisory](https://github.com/advisories/GHSA-ghv9-86vm-4v8m) · [tar advisory](https://github.com/advisories/GHSA-23hp-3jrh-7fpw) · [Vite advisory](https://github.com/advisories/GHSA-587h-7wmj-h5pm) · [esbuild advisory](https://github.com/advisories/GHSA-67mh-4wv8-2f99) |
| Verification required | The NuGet advisory query reported zero vulnerable API packages, including transitive dependencies, from nuget.org. Verify the deployed ASP.NET runtime and container image separately. |
| Verification required | Admin refresh-session cookies use HttpOnly and SameSite=Lax, and Secure depends on `Request.IsHttps`. Refresh and logout require the custom CSRF header. Verify HTTPS, proxy scheme forwarding and same-site browser behavior in staging. Use exact production CORS origins. Review durable storage and retention for admin security events currently held by the in-memory audit store. |
| Verification required | The current tracked env templates contain blanks, placeholders or public identifiers for sensitive settings. History includes placeholder PostgreSQL URLs in `.env.example` and token-like test values. Pattern and literal scans produced no additional confirmed provider keys, JWT signing secrets, database credentials, OTP secrets or private signing keys in current tracked text or tested frontend artifacts. The scan is heuristic and cannot verify secret validity, provider-side settings or all personal data. |
| Verification required | `bhavani_erode_land_records.csv` includes survey numbers and parcel coordinates. Its provenance and authorization for client distribution still need confirmation. The tracked file review found no obvious private seller document uploads. Keep staging copies of documents and research responses outside source control. |

The local environment remains in place. Google OAuth client IDs and restricted client Maps keys are public configuration. Provider, server Maps, mail, signing and database credentials belong in server-side environment configuration. Docker Compose includes development database defaults and should be used only for isolated local development.

## Baseline and final verification

| Check | Baseline | Final |
| --- | --- | --- |
| Backend Debug build | Passed | Passed |
| Backend xUnit with loopback testhost | 90 passed | 90 passed |
| Backend Release publish | Passed | Passed |
| Mobile TypeScript | Passed | Passed |
| Mobile suites, including valuation response and display fixtures, authentication and marketplace API | 53 passed across 8 suites | 53 passed across 8 suites |
| Mobile offline Expo web export | Passed | Passed |
| Admin TypeScript and Vite production build | Passed | Passed |
| Shared TypeScript | — | Passed |
| Isolated production API route and anonymous access checks | Six passed | Six passed |
| Development OpenAPI JSON | HTTP 500 | HTTP 500 |
| Docker image build | — | Docker daemon socket denied access |
| Admin automated suite, native builds and live staging | — | No runnable admin suite configured. Native and live staging checks remain open. |

The restricted shell initially prevented VSTest from opening its local socket. The baseline and final tests used permitted loopback execution. The API smoke checks use only published builds, isolated configuration and anonymous requests. They cover the API root and access controls for the customer profile, seller profile, admin enquiries, valuation and upload routes. Controller routes and DTOs remain unchanged. The Swagger failure originates in the existing multipart upload action's explicit form-binding attribute. A candidate change shifted the response for an anonymous non-multipart request from HTTP 401 to 415 and was reverted to preserve compatibility.

The offline backend tests cover valuation providers, evidence fixtures, authentication, admin authorization, seller and property services, and marketplace interactions. The published valuation prompt matches the tracked source. No paid AI requests, live database writes, migrations, or schema changes were performed. Live PostgreSQL schema compatibility, authenticated cross-client synchronization, browser cookie handling, and end-to-end listing and document uploads still require staging verification.

## Upcoming client requirements

| Requirement | Current implementation and gap |
| --- | --- |
| Server-side-only valuation calculation | The API calculates area estimates. The mobile client renders results and handles display-unit conversions. |
| Mandatory OTP authentication | Email registration requires verified OTP and password recovery uses a code. Existing password and Google login do not require an OTP for every session. |
| Per-user daily valuation limits | Valuation uses an in-process five-per-minute subject or IP limit and a global 20-per-minute limit. A durable daily quota is absent. |
| Bulk data extraction protection | Valuations have limits, and private operations have authorization. Public marketplace and locality routes still need assessment for automated scraping and distributed limits. |
| Research date display | The valuation screen displays `researchDate` when supplied. |
| Independent comparable count | Evidence validation deduplicates eligible observations. The API exposes counts and mobile shows usable comparables when available. Confirm whether the client expects a separately labelled independent count and how it should handle suppressed or indicative evidence. |
| Terms and Conditions | No application-wide publication or versioned acceptance flow was located. |
| Privacy Policy | No application-wide policy surface or versioned acknowledgment flow was located. |

## Next development phase

Coordinate Maps key separation and rotation, then remediate npm advisories on a dedicated branch with Expo and Vite compatibility checks. Verify the production image, database schema, HTTPS admin sessions and mobile/admin workflows against staging data. Address Swagger separately with an upload contract regression check. Confirm the scope of OTP, daily quotas, anti-scraping and legal acceptance before implementation.

The diff modifies 14 tracked files and adds two files. Most of the line changes come from replacing the outdated README. No files were committed or pushed.

Suggested commit message

```text
chore: harden build context and document GreenArt cleanup audit
```
