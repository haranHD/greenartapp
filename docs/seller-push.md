# Seller review push notifications

## Release

1. Apply `database/migrations/008_seller_push.sql` to the API PostgreSQL database. Run the worker under a trusted backend role with access to seller_push under row-level security. Keep the table inaccessible to public clients.
2. Set `SellerPush__Enabled=true` on the API and redeploy. If Expo enhanced push security is enabled, supply `SellerPush__AccessToken` as a backend secret. The API worker needs an always-running instance and outbound HTTPS to exp.host. A sleeping instance delays sends.
3. For Android, register `group.greenart.mobile` in Firebase. Supply the matching Firebase client file as an EAS file variable named `GOOGLE_SERVICES_JSON` or place it at `apps/mobile/google-services.json` locally. Configure the FCM v1 service account key in EAS credentials for the same Firebase project. Keep service account credentials out of the app and repository.
4. For iOS, configure the APNs key and push capability for `group.greenart.mobile` in EAS and Apple Developer. Build and install new native binaries. The Expo project ID is already in app.json.
5. Sign in with a test seller, submit an application or reopen an existing pending application, and grant notification permission. Confirm the device registers before reviewing. Existing pending sellers need to open the updated app at least once.

## Device checks

- Background the app, lock the phone and reject with sample feedback. Check the reason, then open the app and sign in if prompted to read the full review. Keep sensitive personal information out of applicant feedback because lock-screen previews may display it. Internal notes stay private.
- Resubmit, close the app normally and approve. Verify one approval notification. Force-stopping an Android app in Settings can block notifications until it is opened again.
- Repeat in the foreground to check the in-app dialog. Denying permission should leave that dialog functional. Browser sessions receive the in-app dialog only.
- On explicit logout the app attempts to remove the subscription. Offline logout can leave a registration until expiry. Registrations expire after 90 days without renewal. A successful Expo ticket is checked for a receipt after 15 minutes. Provider acceptance does not confirm that the person saw the alert.

See [Expo setup](https://docs.expo.dev/push-notifications/push-notifications-setup/) and [delivery receipts](https://docs.expo.dev/push-notifications/sending-notifications/).
