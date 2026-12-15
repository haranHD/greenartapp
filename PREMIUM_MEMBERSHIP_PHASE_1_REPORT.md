# Landzo Premium membership · Phase 1

15 December 2026

## Where to find it

- **Home → Explore Premium** opens the plan comparison. Active members see a crown and View details.
- **Profile → Account Details → My Membership** shows the account's plan, status, activation, optional expiry and broker-card access. Manage Membership opens plan details and history. The upgrade button is disabled. Google Play Billing and pricing are marked as coming soon.
- **Admin → Membership Management** shows customer statistics, search, filters, sorting, pagination and individual audit history. **Plans & permissions** edits the existing daily allowance, extra searches, broker access and provisional future plan model. Configuration writes use the existing revision check. No price, recurring term or new quota is set.
- Today's search counter covers consumed valuation requests in the existing IST day. The admin denominator is registered Customer accounts, excluding administrators and reviewers. Conversion is current active Premium customers divided by that total. Expired and revoked accounts are counted under Free access as well as being identifiable by their historical Premium status.

## Database and deployment

The implementation is in the workspace. No production change, APK build or deployment was performed. Coordinate the database and API rollout before publishing the updated clients.

Apply the additive migration **once**, using the repository's numbered SQL process after migrations 001–009, or its EF Core wrapper on the same existing schema. The wrapper embeds the same SQL. Do not run both paths. Downgrade is deliberately unsupported to preserve records. Verify the backup and application role on staging before production. The SQL uses a PostgreSQL 15+ security-invoker view. Tests use PostgreSQL 16 with PostGIS. The backfill locks user writes during the transaction, so schedule it appropriately for the account count.

- membership_plans stores Free and Premium model metadata. user_memberships uses user_id as the primary key and permits nullable expiry. Registration inserts Free and a history entry in the account transaction. Existing accounts receive Free with their original registration date. An eligible existing subscription takes precedence, preserving verified access. Existing ended subscriptions retain an expired or revoked status.
- membership_history records registration, migration, simulations and admin configuration events. Per-account events and configuration events can be paged independently. Expiry is evaluated at read time from the server clock. An automatic expiry does not require a background job or create a new payment record.
- plan_feature_permissions projects the established valuation_usage_settings limits and switches. The new extra_searches_enabled flag defaults on to preserve existing Premium quotas. valuation_usage_requests remains the daily ledger. No duplicate counter, wallet or credit records were added.
- The new tables use foreign keys, indexes, RLS and revoked public access. The trusted backend needs appropriate privileges for the registration trigger, reads, writes and audit inserts. Review policies if deployment uses different migration and runtime roles.

## API reference

Authenticated customer reads under `/api/v1/memberships` use the current token identity. Responses are marked no-store.

| Method and suffix | Response |
| --- | --- |
| GET /me | Member, active permissions, plan comparison and recent history |
| GET /plans | Free and Premium limits and benefits, billingAvailable false |
| GET /features | Effective dailyLimit, extraSearches and brokerCard |
| GET /history?page=1 | Current user history, 50 events per page |

All routes below require AdministratorPolicy under `/api/v1/admin/memberships`.

| Method and suffix | Purpose |
| --- | --- |
| GET /summary | Customer counts, conversion and simulation availability |
| GET /users | q matches name, phone, email or user ID. tier, status, sort, descending, page and size control results. Sort keys are name, activation, expiry and usage. Maximum size 100. |
| GET /users/{id} | Customer details, effective access, plans and recent history |
| GET /plans | Plan and feature configuration with revision |
| PUT /plans | Send freeAllowance, premiumAdditionalAllowance, extraSearchesEnabled, brokerCardsEnabled, model and revision. Model accepts Undecided, Recurring or Lifetime. Conflicting revisions return 409. |
| GET /history | Configuration history by default. Supply userId for account events and page for pagination. |
| POST /users/{id}/simulate | Available only on opted-in development hosts. Send state Free, Active, Expired or Revoked and optionally expiresAt for an active grant. |

## Security and development testing

Use a disposable development database and set both `ASPNETCORE_ENVIRONMENT=Development` and `Memberships__EnableSimulation=true` before starting the API. Sign in as an authorized administrator and open **Membership Management → View details** for a test customer. Select Active Premium with optional future expiration, Expired, Revoked or Free. Reopen membership details or foreground the client. Simulation entries identify the actor and Development source. Grants do not alter provider records. Outside opted-in Development the endpoint is removed from route discovery, the service refuses simulation and development assignments are ignored when resolving access.

The mobile provider reloads on login, panel changes, foregrounding, expiry and periodic refresh. It clears on account changes and uses no persistent membership cache. Server-side checks govern search reservations and broker-card editing and publication. Existing advisory locks, idempotent reservations, server clock, active-account checks and rate limits remain in force. The legacy usage adapter uses a maximum-date sentinel for lifetime access while the membership API keeps expiry nullable.

The application host forces existing checkout and verification flags off for Phase 1, including older day-pass routes. No new provider implementation, checkout flow, revenue estimate or purchase was introduced. Legacy payment code and historical records remain in place. The old Usage & Monetization screen remains available for existing administrative operations. Its store switches cannot override the Phase 1 host settings.

## Files changed for Phase 1

Paths below exclude the separate GPS Camera implementation already in the workspace.

- .dockerignore
- Dockerfile
- PREMIUM_MEMBERSHIP_PHASE_1_REPORT.md
- apps/admin-web/src/App.tsx
- apps/admin-web/src/components/MembershipManagement.tsx
- apps/admin-web/src/components/membership.css
- apps/admin-web/src/services/api.ts
- apps/mobile/App.tsx
- apps/mobile/src/__tests__/membership.test.ts
- apps/mobile/src/components/AccountSettings.tsx
- apps/mobile/src/components/MembershipAccess.tsx
- apps/mobile/src/screens/ClientPortalScreen.tsx
- apps/mobile/src/screens/HomeScreen.tsx
- apps/mobile/src/screens/ValuationScreen.tsx
- apps/mobile/src/services/api.ts
- apps/mobile/src/services/membership.ts
- backend/Greenart.Api/Controllers/MembershipsController.cs
- backend/Greenart.Api/Controllers/PremiumController.cs
- backend/Greenart.Api/Data/GreenartDbContext.cs
- backend/Greenart.Api/Data/Migrations/MembershipPhaseOne.cs
- backend/Greenart.Api/Greenart.Api.csproj
- backend/Greenart.Api/Models/Membership.cs
- backend/Greenart.Api/Models/ValuationUsageModels.cs
- backend/Greenart.Api/Program.cs
- backend/Greenart.Api/Services/Memberships/MembershipService.cs
- backend/Greenart.Api/Services/Valuation/ValuationUsageService.cs
- database/migrations/010_memberships.sql
- scripts/testing/check-migrations.sql
- scripts/testing/membership-ui.cjs
- tests/backend/Greenart.Api.Tests/MembershipTests.cs
- tests/backend/Greenart.Api.Tests/PremiumTests.cs

## Verification and remaining rollout checks

- The first full regression run passed all stages. After adding legacy-expiry coverage, the final full run passed migration checks, 82 mobile tests, mobile TypeScript and the Vite production build. The new backend test exposed two fixture issues. The account needed to be saved before its subscription and the synthetic legacy row needed removal before another test queried subscriptions. Only the isolated fixtures changed to resolve these failures.
- The corrected backend rerun passed all 119 tests with zero skipped or failed. Local verification evidence is in `local-artifacts/project-verification/20261215T224415+0530-nZi5JpGa` for the last full run and `local-artifacts/project-verification/20261215T224611+0530-UttfgEqA` for the final backend run.
- `node scripts/testing/membership-ui.cjs` passed Free, Premium and admin browser checks with simulated providers. It exercises membership actions, the disabled upgrade control, account details, audit view, hidden simulation controls and plan configuration. These checks do not use live customer data.
- Existing account migration, new Free registration, nullable expiry, exact expiry, legacy expiry, revocation, search allowance enforcement, broker-card denial, server-side filters, revision conflicts, production isolation and development audit entries are covered by PostgreSQL and service tests. The existing concurrency and midnight-reset tests remain in the suite.
- Verify deployment credentials, actual signed-in sessions, device foregrounding, both platform layouts and a staging migration rehearsal before release. No physical device or live identity provider, map, Title Vault or store transaction was exercised. Existing automated coverage provides regression evidence for these areas only where tests exist.

## Future Google Play Billing work

Confirm the plan model, pricing, benefit rules and store products. Review the retained store code against those decisions before connecting it through IMembershipBillingProvider. Bind proof to the authenticated account, verify server-side, reconcile renewals and revocations idempotently, keep history and assign one effective entitlement. Test restoration, cancellations, refunds, grace periods, expiry and rollback in an isolated store test environment before changing the Phase 1 host restrictions. No payment credentials are required for this phase.
