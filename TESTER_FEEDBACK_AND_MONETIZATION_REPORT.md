# GreenArt tester feedback and monetization report

10 December 2026

## Summary

This change adds customer-safe network feedback, password recovery, a refreshed Account & Settings screen, and server-controlled valuation usage. An authenticated customer starts with three successful checks per India Standard Time calendar day. A fourth check is rejected before research when there is no remaining allowance. Paid checkout remains disabled pending approval of the paid allowance and store setup. Database and browser verification use isolated PostgreSQL and local fixtures.

## Requirement status

| Requirement | Classification | Evidence and limits |
| --- | --- | --- |
| 01. Network errors | Completed and Verified | The API client replaces failure bodies with known customer messages. Tests cover provider errors, session expiry, throttling, configuration errors and the daily limit. |
| 02. Loading and connection recovery | Completed and Verified | Chrome simulated a lost connection, displayed the offline banner, automatically recovered and retained unsaved profile edits. The recovery loop makes at most three health checks. Signed-native network transitions remain pending. |
| 03. Change password | Completed and Verified | The existing endpoint verifies the exact current password, hashes the new password and revokes refresh sessions. Tests cover bad current credentials, exact matching and rejection of the previous password. |
| 04. Mobile design system | Implemented but Not Verified | The shared input renderer normalizes bordered fields across the app. Shared actions, recovery forms, account settings and payment screens use GreenArt’s existing palette. Full per-screen review on signed phones remains pending. |
| 05. Limited-data valuation disclosure | Completed and Verified | Chrome rendered the customer disclosure and confirmed the Low Confidence badge was absent using a browser-mocked valuation. Mobile regression tests cover supported ranges and insufficient-data handling. Stored and administrative confidence remain intact. |
| 06. Forgot password | Completed and Verified | Recovery requires a six-digit email code followed by a short-lived single-use authorization. Tests cover expiry, reuse and Google-only accounts. The browser uses a loopback test mailbox. |
| 07. Daily allowance and mocked day-pass entitlements | Completed and Verified | PostgreSQL checks cover concurrency, failed and repeated requests, lease expiration, the IST midnight boundary, duplicate payment callbacks and refund handling. Chrome confirmed that the fourth check opens the day-pass screen without research. |
| 07. Native checkout and real payment verification | Pending | The store adapters and disabled checkout are implemented. Live verification requires owner approval, store configuration and signed devices. |
| 08. Account & Settings | Completed and Verified | Chrome verified layout, account password change and usage. The account UI also exposes updates, support and reauthenticated deletion. Testing deletion and signed device behavior remains pending, along with approved Terms & Conditions and Privacy Policy URLs. |

## Root causes

- The old mobile client forwarded backend failure messages and sometimes included the configured API URL in network errors. The locality service could return a message naming the Google Maps API key setting. The inspected code paths disclosed configuration information, and the text showed no actual key value. The transport now emits safe messages and selected codes. Known validation messages still explain how to correct input.
- The sign-in screen trimmed passwords before sending them to the API. The password change endpoint hashed the submitted password exactly, so an updated password containing leading or trailing spaces could work in the database and fail through mobile sign-in. Sign-in now submits the exact password. The server also explicitly rejects password changes and resets on Google-only accounts.

## Network and loading

Expo Network detects disconnection and recovery. Confirmed offline state shows the internet message. Transport or gateway outages with an available network show the service message. Timeout, session expiry, rate limits, configuration, and unexpected errors have distinct customer messages. A recovery attempt rechecks the service, and a restored connection refreshes account and other safe read data. Payments, submissions and paid valuation operations require an explicit action except for same-request valuation polling and store reconciliation.

## Password and account security

Recovery uses the existing mail sender with a bounded background delivery queue. The email request returns the same response for unknown, ineligible and cooldown-limited accounts. Codes expire after five minutes, resends have a 60-second cooldown, and five invalid attempts disable the challenge. Attempts persist in PostgreSQL. Successful code verification atomically replaces it with a hashed recovery authorization. A reset consumes that authorization and revokes refresh sessions. Database row locks coordinate credential changes with sign-in and refresh token rotation. Previously issued access tokens retain their existing expiry.

Account Settings supports protected profile updates, password changes, payment history, version checking, and secure deletion confirmation. Deletion requires the current password or a fresh Google identity for a Google-only user. It deactivates the account, anonymizes its login/profile row and revokes sessions. Associated marketplace, audit and document records remain subject to their existing retention processes.

## Daily usage enforcement

1. The updated client sends a stable UUID for each deliberate valuation and reuses it for its polling and uncertain retries.
2. The server identifies the user from the authenticated session and the day from its own clock in `Asia/Kolkata`. The per-minute limits still apply.
3. A short PostgreSQL transaction locks usage for that account, checks remaining balances and reserves a free check first, then an eligible paid check. An allowance failure returns HTTP 429 before dispatching research.
4. The server finalizes one check for an available, positive supported result. Failed, invalid, insufficient and abandoned requests do not consume an allowance. Expired reservations stop holding a slot. A cached valuation counts once for a deliberate check.
5. Replaying the same UUID never starts a second charge or new research after the check was consumed. It can replay the existing authorized snapshot. Live responses that cannot be stored use a short in-process replay window and an already-completed response if that copy is unavailable. Reopening a recent result and changing units are local operations.

The ledger stores request identity, status, timing and existing snapshot references. It does not create a second persistent valuation dataset. The pricing model, evidence validation, historical valuation snapshots and monthly refresh settings retain their existing behavior.

## Payment integration

Play Billing and StoreKit are wired through Expo IAP 6.7.2, with checkout price read from the store. One checkout reservation per account limits overlapping attempts. The server verifies the product and account association with the provider, records a unique reference, saves the entitlement before consumption or finishing, and expires it at the next IST midnight following the store purchase. A verified refund or revocation removes access going forward. The reconciliation worker rechecks recent purchases when store verification has been authorized. Tokens are encrypted using ASP.NET Data Protection and excluded from admin API responses. The admin shows database-backed usage, revenue, payment states and configuration audit entries. [Expo IAP setup and SDK 57 compatibility](https://www.openiap.dev/docs/setup/expo) · [Google Play verification and fraud prevention](https://developer.android.com/google/play/billing/security) · [App Store transaction verification](https://developer.apple.com/documentation/appstoreserverapi/get-transaction-info)

The proposed ₹49 price and additional paid allowance still require owner approval. Configure the price in each store and the allowance and cap in GreenArt. The paid allowance defaults to zero. The server checkout approval flag defaults to false and the database announcement setting defaults to disabled. Mocked verification used ₹49 INR purely as fixture data. Signed native store checkout, real receipt verification and provider request timing remain pending.

Web checkout remains a separate decision. A hosted Indian gateway such as Razorpay can support a web-only store flow with backend order creation, payment verification and signed, deduplicated webhook events. This release leaves web checkout unavailable. [Razorpay test and verification guidance](https://razorpay.com/blog/payment-gateway-testing)

## API and database changes

| Route | Purpose |
| --- | --- |
| `POST /api/v1/auth/change-password` | Verifies the current password and rotates credentials and refresh sessions. |
| `POST /api/v1/auth/forgot-password` | Starts email recovery with a generic response and resend timing. |
| `POST /api/v1/auth/forgot-password/verify` | Exchanges a valid code for a single-use recovery authorization. |
| `POST /api/v1/auth/reset-password` | Consumes recovery authorization and changes the password. |
| `POST /api/v1/me/delete` | Performs a reauthenticated account deletion. |
| `POST /api/v1/estimates/area-market` | Enforces daily usage and requires an idempotency key for customer requests. |
| `GET /api/v1/estimates/usage` | Returns current usage and the next IST reset. |
| `GET /api/v1/valuation-payments` | Returns the authenticated customer’s recent payment history. |
| `POST /api/v1/valuation-payments/checkout` | Reserves a store checkout for the authenticated account. |
| `POST /api/v1/valuation-payments/checkout/{checkoutId}/cancel` | Releases the customer’s cancelled checkout reservation. |
| `POST /api/v1/valuation-payments/verify` | Verifies store proof and applies entitlement changes exactly once. |
| `GET /api/v1/admin/valuation-monetization` | Returns database metrics, filters and payment pages for an active administrator. |
| `PUT /api/v1/admin/valuation-monetization/settings` | Saves settings with a revision check and audit entry. |

- [Migration 005](database/migrations/005_daily_valuation_usage.sql) adds usage settings, reservations, payment and entitlement records, checkout holds and audit rows. It seeds the free allowance of three without enabling checkout.
- [Migration 006](database/migrations/006_password_recovery.sql) adds recovery attempt and resend metadata to `public.users`. Both migrations were exercised on schema-only isolated databases.

## Modified files

| Area | Main files |
| --- | --- |
| Backend account and errors | `AuthController.cs`, `AuthRequests.cs`, `AuthResponses.cs`, `AuthService.cs`, `RecoveryEmailQueue.cs`, `AuthModels.cs`, `LocalityService.cs`, `LocationService.cs` |
| Backend usage, billing and configuration | `EstimatesController.cs`, `ValuationMonetizationController.cs`, `ValuationUsageModels.cs`, `ValuationUsageService.cs`, `StorePurchaseVerifier.cs`, `ValuationPaymentService.cs`, `ValuationRequests.cs`, `ValuationService.cs`, `PersistentValuationService.cs`, `GreenartDbContext.cs`, `Program.cs`, `.env.example` |
| Mobile API and screens | `App.tsx`, `services/api.ts`, `services/apiErrors.ts`, `services/auth.ts`, `services/googleIdentity.ts`, `screens/AuthGatewayScreen.tsx`, `screens/ClientPortalScreen.tsx`, `screens/ValuationScreen.tsx` |
| Mobile components and styling | `AccountSettings.tsx`, `PasswordRecoveryView.tsx`, `PremiumDayPass.tsx`, `ConnectionStatus.tsx`, `LoadingStatus.tsx`, `FormField.tsx`, `AppText.tsx`, `ScreenButton.tsx`, `AppUpdateGate.tsx`, `LandValuationCard.tsx`, `NativeInteractiveMap.web.tsx`, `screenUI.ts` |
| Admin and shared contracts | `apps/admin-web/src/App.tsx`, `UsageMonetizationView.tsx`, `operationalForms.css`, `apps/admin-web/src/services/api.ts`, `packages/shared-types/src/auth.ts`, `valuationUsage.ts`, `index.ts` |
| Package configuration and tests | `apps/mobile/app.json`, `apps/mobile/package.json`, `package-lock.json`, `AuthServiceTests.cs`, `ValuationUsageTests.cs`, `apiErrors.test.ts`, `areaValuation.test.ts`, `marketPriceRange.test.ts` |

## Verification

- **97 backend tests passed** with fresh isolated PostgreSQL and mocked research and store services. [Backend test results](local-artifacts/tester-feedback-2026-12-10/backend-final.log)
- **62 mobile tests passed**. Mobile TypeScript, Expo Doctor **21 of 21**, Expo web export and Android and iOS Hermes bundles passed. [Expo exports](local-artifacts/tester-feedback-2026-12-10/mobile-export-final.log) · [Mobile test results](local-artifacts/tester-feedback-2026-12-10/mobile-final-tests.log) · [Expo Doctor](local-artifacts/tester-feedback-2026-12-10/expo-doctor.log)
- Admin production build and protected data integration. [Admin build](local-artifacts/tester-feedback-2026-12-10/admin-build.log) · [Protected API checks](local-artifacts/tester-feedback-2026-12-10/api-results.log)
- The authenticated fixture returned HTTP 429 with `DailyValuationLimit` on the fourth attempt. [Quota HTTP test](local-artifacts/tester-feedback-2026-12-10/quota-http.log)
- Chrome verified local email recovery and rejected a reused code and old password. The final browser run verified exact-password sign-in after a change, offline/reconnect with unsaved edits, the fourth-check dialog, and the admin settings and payment-history view. [Recovery run](local-artifacts/tester-feedback-2026-12-10/browser.log) · [Final browser run](local-artifacts/tester-feedback-2026-12-10/browser-final.log) · [Limited-data fixture](local-artifacts/tester-feedback-2026-12-10/browser-disclosure.log)

## Screenshots

Screens show only isolated fixture accounts and usage.

- Account & Settings at 390 px. [Before](local-artifacts/tester-feedback-2026-12-10/screenshots/account-before.png) · [After](local-artifacts/tester-feedback-2026-12-10/screenshots/account-after.png)
- [Sign-in and Forgot Password link](local-artifacts/tester-feedback-2026-12-10/screenshots/signin-after.png)
- [Password recovery code entry](local-artifacts/tester-feedback-2026-12-10/screenshots/password-recovery.png)
- [Offline banner and retained form](local-artifacts/tester-feedback-2026-12-10/screenshots/network-offline.png)
- [Limited-data estimate with a mocked valuation](local-artifacts/tester-feedback-2026-12-10/screenshots/limited-data-valuation.png)
- [Day-pass screen at the daily limit](local-artifacts/tester-feedback-2026-12-10/screenshots/day-pass-disabled.png)
- [Admin Usage & Monetization](local-artifacts/tester-feedback-2026-12-10/screenshots/admin-usage-monetization.png)

## Deployment and native verification

Apply the migrations after taking and verifying an application database backup and checking the runtime role’s permissions. Roll out the backend and updated mobile clients together because customer valuations now require an idempotency key. Keep checkout approval disabled while confirming the default allowance and testing recovery email delivery. Production deployment and authorization remain pending.

Before activating payments, obtain approval for the daily paid allowance and cap, configure and publish the appropriate repeatable consumables at the approved store price, provision least-privilege store verification credentials, and deploy a persistent shared protected key ring. Distribute signed internal builds and test each store’s pending, cancelled, successful, interrupted, refunded and midnight-boundary payment flows on physical devices. Test mobile keyboard behavior, screen sizes, Back, safe areas and store handoff on those devices as well. The web and Hermes exports verify JavaScript builds.
