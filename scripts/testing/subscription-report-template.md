# GreenArt Premium implementation and verification

## Executive summary

Version {{VERSION}}, based on commit `{{COMMIT}}`. The implementation adds Google Play monthly subscriptions, server-owned Premium quota, Broker Cards, administration, and an isolated test runner. Production checkout requires independent server approval and store configuration.

## Requirement coverage

| Requirement | Classification | Evidence and limits |
| --- | --- | --- |
| Free and Premium quotas, midnight IST, idempotency, in-flight reservations | {{BACKEND_CLASS}} | PostgreSQL tests exercise activation after use, state changes, account binding, and concurrent limits. |
| One-time Day Pass checkout and existing payment history | {{BACKEND_CLASS}} | Mocked existing integration tests. Production allowance and checkout remain approval-gated. |
| Google Play subscription validation, restoration, lifecycle signals, and reconciliation | Implemented but Not Verified end to end | Parser and PostgreSQL tests use a mocked verifier. Actual Play order lookup, Pub/Sub and signed native purchases require configured store testing. |
| iOS recurring StoreKit Premium | Pending | Monthly Premium currently uses Google Play. Existing iOS Day Pass remains available subject to approval. |
| Broker profile, consent, eligibility, public link, QR, and web download | Implemented but Not Verified end to end | PostgreSQL tests exercise ownership, suspension and expiry. Native rendering and photo sharing require device verification. |
| Member and administrator interfaces | Implemented but Not Verified end to end | Build and TypeScript stages are recorded below. Automated signed-device review and authenticated admin browser review remain pending. |
| Verified subscription revenue and refunds | Implemented but Not Verified end to end | INR totals count observed Google Play orders that are still processed. Full and partial refunds are counted separately. Historical orders predating GreenArt observation and missing order data are outside the totals. |
| Additive schema changes and reusable Ubuntu test runner | {{MIGRATION_CLASS}} | Tests create a new PostgreSQL cluster using a private Unix socket and apply migration 007 twice. |
| Production rollout | Blocked | Owner approval, a verified backup, store products, key ring, provider credentials and signed builds are required. |

## Business rules

Free and Premium share the non-Day-Pass ledger. Premium adds five daily searches by default to the configured three free searches. Changing plans mid-day keeps prior consumption and reservations. Existing Day Pass balances remain available until midnight IST, including after activating Premium. Premium checkout is hidden while a verified Day Pass remains, and existing Premium members cannot reserve a new Day Pass. Purchases already in progress may still complete. Extra checks never roll over.

Only provider-verified subscriptions with effective start and expiry times and an eligible status grant access. Active, grace and cancelled-with-time-remaining states are eligible. Pending, paused, hold, expired, revoked and superseded records are ineligible. Google Play controls recurring prices and cancellation.

## Database and endpoints

Migration `007_premium_membership.sql` adds disabled-by-default feature flags and quota configuration to valuation usage settings, plus subscription, lifecycle and Broker Card tables with foreign keys, indexed lookups and restricted access. The migration preserves existing data. No application database is part of the test runner.

- `GET /api/v1/premium/membership` returns active membership, checkout availability and subscription activity.
- `GET /api/v1/valuation-payments` includes the caller’s verified subscription orders alongside Day Pass history.
- `POST /api/v1/premium/checkout` reserves an eligible Play checkout.
- `POST /api/v1/premium/verify` verifies Android purchase proof.
- `POST /api/v1/payment-notifications/google-play` authenticates Pub/Sub and retrieves the subscription from Play.
- `GET|PUT /api/v1/premium/broker-card` reads or updates the caller's profile.
- `GET /api/v1/broker-cards/{brokerId}` returns only eligible, consented public profile fields.
- `GET /api/v1/admin/premium`, `PUT /api/v1/admin/premium/settings`, and `PUT /api/v1/admin/premium/broker-cards/{brokerId}` protect management and audit writes with active administrator authorization.

## Modified files

```text
{{MODIFIED_FILES}}
```

## Automated verification

{{TEST_EVIDENCE}}

The backend stage covers regressions and mocked payment and AI integrations. The mobile stage covers Node test suites and the separate TypeScript stage checks app contracts. The admin stage checks the production build. Where present, screenshots below come from a browser fixture with mocked API responses. No live charge or signed store device test was performed.

## Security and rollout

Purchase tokens are hashed for lookup and encrypted at rest for reconciliation. Provider account IDs bind tokens to GreenArt users. Notification authentication validates Google signatures, issuer, configured audience, verified email and configured Pub/Sub principal. A final refund and a replaced purchase are protected against older provider snapshots. Public Broker Cards use an opaque identifier, explicit phone consent and current entitlement checks. Membership is a GreenArt product benefit.

Take and verify a production backup before separately approving migration 007. Configure the Google Play monthly auto-renewing product, service account, authenticated Pub/Sub push audience and service email, stable shared protected key ring, and HTTPS broker public origin. Keep `PREMIUM_CHECKOUT_APPROVED` false until approval and signed internal test coverage. Run an authenticated admin/browser check, then validate purchase, restore, cancellation, renewal, hold and refund through store test accounts before release.
