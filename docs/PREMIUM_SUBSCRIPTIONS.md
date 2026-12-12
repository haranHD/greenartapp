# Premium subscriptions and Broker Cards

## Rollout

1. Verify a backup of the application PostgreSQL database. Apply `database/migrations/007_premium_membership.sql` before deploying the matching backend. On a fresh isolated instance, `bash scripts/run-project-tests.sh --migrations` applies the repository's additive migrations against a test baseline.
2. Configure an Android monthly auto-renewing base plan in Google Play using `premium_monthly_499` or set `PLAY_PREMIUM_PRODUCT` to the approved SKU. Configure Day Pass separately as the one-time consumable `day_pass_49` through the existing Usage & Monetization settings. Store Console owns pricing.
3. Configure least-privilege Play Developer API access with `PLAY_BILLING_SERVICE_EMAIL` and `PLAY_BILLING_PRIVATE_KEY`. Set `PLAY_RTDN_AUDIENCE` and `PLAY_RTDN_SERVICE_EMAIL` to the audience and service account used by authenticated Pub/Sub push to `POST /api/v1/payment-notifications/google-play`. Use the same persistent protected ASP.NET Data Protection key ring on all instances.
4. Set `BROKER_CARD_PUBLIC_ORIGIN` to the HTTPS origin of the Expo web deployment. Share links use `/?broker=<uuid>` and the public web screen checks current eligibility through the API.
5. Leave `PREMIUM_CHECKOUT_APPROVED`, `VALUATION_CHECKOUT_APPROVED`, and `PLAY_BILLING_ALLOW_TEST_PURCHASES` false in production until the appropriate configuration and approval are in place. Set the benefit and new-checkout flags independently in the admin UI. To reconcile existing subscriptions without allowing new payments, enable `PREMIUM_VERIFICATION_ENABLED` after Play credentials and Pub/Sub are approved. Monthly StoreKit Premium and web purchasing remain pending.

## Quotas

At midnight IST the usage day changes. Free allowance defaults to three, and Premium adds five configurable checks to the same ledger. Activation never clears consumed checks. Failed checks release their reservation, and deliberate cached checks use the existing idempotency rules. A Day Pass issued previously remains usable for its verified expiry. GreenArt blocks new Day Pass checkout for active Premium users and new Premium checkout while a verified Day Pass is active to avoid duplicate purchases. Existing checkout reservations are shared across both payment types.

## Store and finance

Store-verified active, grace-period and cancelled subscriptions may grant benefits through verified expiry. Pending, paused, account-hold, expired, revoked and replaced purchases are ineligible. Pub/Sub notifications prompt an authoritative read. The reconciler periodically rechecks recorded purchases, and users can restore Play purchases explicitly. The code acknowledges verified eligible purchases after saving the entitlement.

Premium revenue reflects observed, successfully processed INR orders. Full refunds and cancelled orders for the currently verified payment remove benefits. Partial refunds are counted separately, and the revenue total excludes those orders. Historical refund amounts and orders never observed by GreenArt are outside the aggregate. Reconcile against Play Console for accounting.

## Verification

Run `bash scripts/run-project-tests.sh --all` after installing workspace dependencies with the version pinned in `.nvmrc`, restoring .NET packages and installing PostgreSQL with PostGIS, Python 3 and the .NET 8 SDK. Targeted modes cover backend, mobile, admin, subscription and migrations. The script writes the raw verification stages and generated reports to `local-artifacts/project-verification/` and exits non-zero if a required check fails.

Use signed internal Android builds and separate Play test accounts for lifecycle testing. Provider credentials and native device tests are required to verify Play checkout, account binding, cancellation, restore, renewal, hold, refund, and Pub/Sub delivery. The automated suite uses isolated database records and mocked provider responses.
