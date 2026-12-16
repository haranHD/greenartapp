# Android and iOS release readiness

16 December 2026 · GreenArt Properties

**Release decision — hold both store submissions.** Automated checks passed. No physical device, signed native build, store sandbox, live identity provider or deployed staging service was tested. Real payments remain disabled. The existing display name is provisional.

## Implemented in the shared project

| Area | Change and scope |
| --- | --- |
| Expo and EAS | Retained the existing package and bundle identifier `group.greenart.mobile`, project ID, updates and fingerprint policy. Android-specific Linux paths now stay in Android build settings. Production targets store distribution, Android App Bundle and iOS hardware. Preview uses internal device distribution. Added only the SDK-compatible Expo Apple Authentication and SecureStore modules. A new native build is required. |
| GPS Camera and permissions | Reused the existing draft, live fix, evidence preview, upload and moderation flow. Kept foreground coarse/fine location and camera. Removed gallery-wide authorization from the picker flow and blocked broad Android media/storage, microphone and background location permissions. iOS has purpose strings for photos, camera and foreground location. GPS controls wrap and respect side insets as well as top and bottom. |
| Uploads | Existing system image picker requests a compatible iOS representation. Listing uploads handle picker errors and infer missing MIME types for supported extensions. The vault checks PDF type. Existing cached document picks, multipart transport, size limits and server validation remain. Unsupported HEIC may still require a JPEG export. |
| Maps | Reused the Google Maps JavaScript WebView. Optional platform-specific WebView keys fall back to the shared key. No parallel native map SDK or changes to valuation logic. |
| Identity | iOS Google sign-in uses an environment-provided client ID and reversed callback scheme. Removed an unused demo login handler. Added the native Apple button, cancellation handling, API challenge, signed token verification and deletion reauthentication. The API checks Apple keys, issuer, audience, lifetime, verified email and single-use nonce. Existing account and session services use an apple-prefixed subject in the existing unique identity column. Email collisions require the existing sign-in method. No automatic Apple linking. |
| Sessions | Native refresh tokens use Expo SecureStore with device-only iOS accessibility. Access tokens stay in memory. Startup refreshes the session, rotation replaces the stored token and logout requests deletion. Storage failure falls back to memory. Web session storage remains unchanged. |
| Push and links | Existing seller review registration uses the EAS project ID with config fallback. Tapping a seller review notification refreshes data while the listener is active. Exact custom links `group.greenart.mobile://home`, `group.greenart.mobile://profile` and `group.greenart.mobile://membership` wait for authentication. Unknown routes and token-bearing URLs are ignored. Verified HTTPS links are outside this implementation. |

The existing mobile app, API, database and admin panel remain shared. No new database migration, visual redesign, bottom navigation changes, valuation engine edits, store submission or deployment.

## Membership and payments

Phase 1 still reads server entitlements, permissions and history. The plans response adds disabled store descriptors for Android purchase tokens and iOS signed transactions. Optional API settings are `PLAY_PREMIUM_PRODUCT` and `APPLE_PREMIUM_PRODUCT`. The shared verifier interface includes provider and product identity. No default membership price or fallback subscription SKU is required. The older subscription screen no longer displays a provisional paid price.

The app blocks legacy checkout initialization. The API startup overrides for `PREMIUM_CHECKOUT_APPROVED`, `PREMIUM_VERIFICATION_ENABLED` and `VALUATION_CHECKOUT_APPROVED` remain false. Catalog metadata cannot unlock features. Existing expo-iap, Play subscription handling and day-pass verification were retained. **StoreKit subscription verification and entitlement synchronization remain unfinished.** Existing Apple day-pass handling cannot establish subscription status.

Before a separate activation review, connect and test the provider adapters against approved products. Verify ownership, environment, app ID, product, replay protection, restoration, renewals, pending purchases, expiry, cancellations, refunds and revocations in both store test environments. Check server notifications, duplicate delivery and reconciliation against the existing ledger. Display localized store prices only. Keep checkout disabled throughout preparation.

## Automated checks

| Check | Result |
| --- | --- |
| Mobile `npm test` from apps/mobile | 87 passed. Includes GPS rules, membership, auth, links, picker types, provider mapping, mocked Apple API routes and mocked SecureStore rotation/deletion. |
| Mobile `npx tsc --noEmit` | Passed. |
| Expo config introspection | Passed with local settings and a synthetic iOS Google client ID. Inspected permissions, URL schemes, Apple entitlement and development push entitlement. Signed entitlements remain unchecked. |
| Expo export for Android and iOS | Both Hermes JavaScript bundles generated. This checks bundling only. |
| Backend `scripts/testing/test-database-migrations.sh --backend` with a temporary report directory | 121 passed, zero skipped on isolated PostgreSQL 16/PostGIS. Includes GPS evidence, membership, auth, a locally signed Apple JWT with wrong-audience and replay checks, and disabled catalog tests. The earlier filtered run skipped two database tests, both covered here. |

## External accounts and release blockers

1. Confirm EAS project access, production HTTPS `EXPO_PUBLIC_API_URL`, signing credentials, identifiers, developer accounts, store listings and privacy disclosures. Configure Apple certificates, provisioning, Sign in with Apple and push capabilities. Confirm distribution APNs entitlement in the signed archive. Build preview and production candidates and inspect native logs. No iOS submission credentials were added.
2. Register Android signing fingerprints including Play App Signing, iOS bundle OAuth client and web audience. Set `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID`, `EXPO_PUBLIC_GOOGLE_IOS_CLIENT_ID` and API `GOOGLE_OAUTH_CLIENT_IDS`. Configure the iOS ID at build time. The iOS Google button is hidden without it.
3. Set API `APPLE_SIGN_IN_CLIENT_ID` to the native bundle audience. Validate Apple private relay, returning users and cancellation. Apple challenges live in process for five minutes. Use sticky routing or implement atomic shared nonce consumption before multi-instance rollout. Complete Apple authorization-code exchange and provider token revocation on deletion before release. Local account deletion alone does not revoke Apple authorization.
4. Restrict Maps JavaScript keys and test referrers for the existing WebView base URL on both platforms. Set `EXPO_PUBLIC_GOOGLE_MAPS_ANDROID_WEBVIEW_KEY` and `EXPO_PUBLIC_GOOGLE_MAPS_IOS_WEBVIEW_KEY` or the existing `EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY`. Keep geocoding `GOOGLE_MAPS_API_KEY` server-side. Client keys are public.
5. Supply `GOOGLE_SERVICES_JSON`, FCM v1 and APNs credentials through the appropriate build and push services. Configure API `SellerPush:Enabled` and access token as applicable. Keep private keys and service credentials out of public Expo variables.
6. Store products, merchant agreements, Play API service access and App Store Server API credentials still require setup or confirmation. No live charge or product verification was attempted.

## Physical device acceptance — all pending

Run on a small Android phone and a current Android device, a compact and a notched iPhone, and an iPad while tablet support is enabled. Record OS, build number, result and evidence for each.

- Fresh install, upgrade, launch, background/resume, offline restart, refresh rotation, logout, revoked session and reinstall. Check Keychain and Android backup behavior.
- Camera and location denial, permanent denial, Settings recovery, approximate location, disabled GPS, stale fix, flash, lens switching, orientation, retake and upload. Confirm private originals and stamped evidence in staging.
- Gallery, limited Photos, HEIC, cloud files, Android content URIs, PDFs, missing metadata, oversize files, interrupted upload and retry. Inspect keyboard, large text, safe areas and bottom navigation.
- Google sign-in on both platforms, Apple sign-in and deletion on iOS, maps, geocoding and custom links before and after authentication. Test cold and warm starts.
- Push permission allow/deny, foreground, background, terminated launch, tap, token rotation, logout and account switching. Check seller review refresh and privacy.
- Confirm all purchase entry points stay disabled and existing memberships still match the admin panel.

Implementation references include [Expo Apple Authentication](https://docs.expo.dev/versions/latest/sdk/apple-authentication/) and [Apple identity verification](https://developer.apple.com/documentation/signinwithapple/verifying-a-user).
