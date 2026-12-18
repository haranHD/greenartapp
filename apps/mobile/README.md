# @greenart/mobile — Customer Mobile Application

Native customer mobile application for **Greenart Properties: Land Market Rate Analyst**.

## Technology Stack
- **Framework:** React Native
- **Runtime & Tooling:** Expo SDK 57, TypeScript
- **Mapping:** `react-native-maps` / Leaflet web fallback
- **Target OS:** Android & iOS

## Running Locally

Use Node 22.13 or later and npm 10 or later. Run these commands from the repository root.

```bash
npm ci
npm run start --workspace @greenart/mobile
```
- Press `a` to open Android Emulator / connected device.
- Press `i` to open iOS Simulator.
- Press `w` to open web preview.


## Land OG Android releases

The installed app checks Expo for a compatible update at launch without waiting for the download. After downloading, the update normally runs on the next cold launch. The existing store update prompt handles native releases separately. APKs built before this setup need replacing once.

### First builds

Run from `apps/mobile` after installing dependencies at the repository root. Use the existing Expo project and Android signing key.

```bash
npx eas-cli@28.3.0 login
npx eas-cli@28.3.0 build --platform android --profile preview
npx eas-cli@28.3.0 build --platform android --profile production
```

- Install the preview APK on a test device. Use the named preview profile, not the legacy preview~ profile.
- Upload the production AAB manually to the Google Play internal testing track for the first submission. Confirm signing, app version code and Google sign-in with the Play signing certificate. Later EAS submissions default to an internal draft. Publishing publicly requires a separate Play Console release.
- Both builds should use matching native configuration, including Google services when enabled. Compare their Android runtime fingerprints in Expo before promoting a candidate. If the runtime changes, build the new binaries first.
- Keep the preview and production channels mapped to their respective same-named branches. Configure production public API, Maps and legal URL settings in Expo if they differ from the app defaults. The release script supplies the public OAuth client IDs from eas.json. Local .env files are ignored by Git. Never put credentials in EXPO_PUBLIC_ variables.

### GitHub Actions

After pushing to main, create GitHub environments named **preview** and **production**. Restrict deployments to main and configure required reviewers for production where available. Store an Expo access token with project publishing access as the environment secret **EXPO_TOKEN** in each environment. Protect workflow changes and limit access to both credentials because Expo tokens may have project-wide permissions.

Pushes to main and pull requests only run tests and TypeScript. Use **Actions → Land OG Android → Run workflow** on main to release.

1. Choose **preview**. The candidate uses production public settings so the same bundle can be promoted without rebuilding. Test with a safe account since the candidate can reach live services. Record the Android update group ID shown by Expo.
2. Confirm the candidate runtime matches the intended production build. Cold-start the preview app online, allow time for download, then close and reopen it. Test Google login, map selection, valuation and the changed feature.
3. Choose **promote**, paste the tested preview group ID and type **PRODUCTION**. Approve the GitHub deployment if required. This republishes that exact group to production, even if main has changed.
4. For **rollback**, use a known-good production group ID with the same runtime and type **PRODUCTION**. If no previous OTA exists, use Expo's rollback-to-embedded option for that runtime. Native issues require a corrected Play build.

Use OTA for compatible fixes within Play policy. Ship native changes, permission changes and significant new functionality through Play review. Neither a Git push nor a workflow run submits an AAB to Google Play.
