# GreenArt Properties

GreenArt Properties provides land market estimates, a property marketplace, and an administrative portal for reviewing accounts, sellers, documents, listings, and enquiries.

## Architecture

| Path | Role |
| --- | --- |
| `backend/Greenart.Api` | ASP.NET Core .NET 8 controllers, authentication, valuation, marketplace services, and EF Core persistence with Npgsql and PostGIS |
| `apps/mobile` | Expo SDK 51 and React Native customer app with Android, iOS, and web entry points |
| `apps/admin-web` | React 18, TypeScript, and Vite administrative portal |
| `packages/` | Shared TypeScript types and API contract references |
| `database/`, `infra/` | SQL and local PostgreSQL/PostGIS tooling |
| `tests/backend/`, `apps/mobile/src/__tests__/` | xUnit and mobile regression suites |
| `docs/` | Operational and historical references, including the current [cleanup report](docs/CODEBASE_CLEANUP_REPORT.md) |

The API calculates area valuations and returns results to the mobile client. The configured research path uses Tavily Search and Extract with source permission checks, or the supported native provider path. Authorized deployments can reuse validated prices through the [PostgreSQL valuation history and refresh](docs/VALUATION_HISTORY_AND_REFRESH.md). The server validates comparable evidence, normalizes units, and assembles estimates with confidence and source information. The mobile client presents the result and converts display units. Evidence availability and permissions affect which estimates can be returned.

## Local setup

Use the .NET 8 SDK and runtime, a Node.js version compatible with Expo SDK 51 and Vite 5, npm, and PostgreSQL 16 with PostGIS 3.4. The regression run used Node.js 18.19.1. Docker Compose is optional. Native development also requires the appropriate Android or iOS tooling.

1. Run `npm ci` from the repository root.
2. Copy `.env.example` to `.env` if a local file does not already exist. Supply local server credentials and keep the file private.
3. Connect to an existing compatible PostgreSQL/PostGIS database through `DATABASE_URL` or `DB_*`. For an isolated local instance, run `docker compose -f infra/docker/docker-compose.yml up -d` and use the mapped port 5433. This starts the database service. The API does not initialize or migrate the application schema on startup. Review the SQL in `database/` and `docs/sql/` against the target schema before any schema work.
4. Run `dotnet run --project backend/Greenart.Api` from the repository root. The API defaults to port 5039, and the Swagger UI is enabled at `/swagger` in Development. The OpenAPI document currently fails to generate for the multipart upload action, as recorded in the cleanup report.
5. Set frontend variables in each app's local environment or build environment. Run `npm run dev -w @greenart/admin-web` for the admin portal on localhost port 5173 and `npm run web -w @greenart/mobile` for mobile web. Use the mobile workspace's `android` and `ios` scripts for native development. Physical devices need an API URL they can reach.

## Environment variables

| Setting | When to configure |
| --- | --- |
| `DATABASE_URL` or `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD` | Required for database-backed functions. Use a deployment-managed connection and restricted role. |
| `JWT_SECRET_KEY` | Required for issuing and validating authenticated sessions. Store a strong random value server-side. `JWT_ISSUER` and `JWT_AUDIENCE` override defaults. |
| `ALLOWED_CORS_ORIGINS` | Set exact HTTPS origins for deployed browser clients, including the admin portal. |
| `EMAIL_PROVIDER` and `SMTP_*` or `RESEND_API_KEY` and `RESEND_FROM_EMAIL` | Required for OTP email delivery. Provide credentials and a verified sender for the selected provider. |
| `GOOGLE_OAUTH_CLIENT_IDS` or `GOOGLE_CLIENT_ID` | Required for Google sign-in. Use the configured OAuth audiences. |
| `GOOGLE_MAPS_API_KEY` | Server-only key for geocoding and Places. `GEOCODING_DEFAULT_REGION` is optional. |
| `AI_PROVIDER`, `ANTHROPIC_API_KEY` or `OPENAI_API_KEY` | Required for live AI valuation. Keep the approved model, settings, and research configuration. |
| `LAND_RESEARCH_PROVIDER`, `TAVILY_API_KEY`, and configured source permissions | Required when Tavily is selected. Keep the API key server-side. The source host variables complement the permission registry. |
| `VALUATION_STORAGE_ENABLED`, `PORT`, `ASPNETCORE_URLS`, `ASPNETCORE_ENVIRONMENT` | Optional server overrides. Enable valuation storage only after the additive migration and approval of source and geocoding retention. `VALUATION_CACHE_TTL_HOURS` defaults to 720 and `VALUATION_CACHE_MAX_AGE_HOURS` defaults to 1440. Scheduled refresh is disabled by default. |
| `EXPO_PUBLIC_API_URL`, `VITE_API_BASE_URL` | Set deployed API base URLs, including `/api/v1`, for the respective clients. |
| `EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY`, `EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY`, `VITE_GOOGLE_MAPS_WEB_KEY`, `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID` | Client-visible values for maps and Google sign-in. Restrict map keys by application or origin and enabled API. |
| `EXPO_PUBLIC_VALUATION_FIXTURES` | Optional development preview flag. Use `1` for the built-in valuation preview in a development build. |

See [the environment template](.env.example) for provider options and defaults. Every value exposed via `EXPO_PUBLIC_*` or `VITE_*` is readable by clients.

## Build and test

Run from the repository root.

```sh
dotnet build backend/Greenart.sln
dotnet test backend/Greenart.sln
dotnet publish backend/Greenart.Api -c Release

npm exec -w @greenart/mobile -- tsc --noEmit
npm test -w @greenart/mobile
npm run build -w @greenart/mobile
npm run build -w @greenart/admin-web
```

The admin build runs TypeScript checking before Vite. There is no runnable admin test suite configured. Backend provider tests stub network responses and mobile valuation tests use local fixtures. VSTest requires loopback access for its test host.

## Deployment preparation

Serve the admin production build and API over HTTPS. Verify the admin refresh cookie and CSRF flow with the actual domain and proxy topology. The cookie is `SameSite=Lax` and its `Secure` flag follows `Request.IsHttps`. Inject server secrets at runtime through the deployment environment and confirm the deployed database schema, backups, and access controls before release.

The repository Dockerfile builds the API from the repository root. For a client release, build the frontend with only public configuration, verify Maps restrictions, and run staging smoke tests against an approved database and identities. Customer OTP is used for email registration and recovery, and valuation limits currently operate per minute in each API process. See the [cleanup report](docs/CODEBASE_CLEANUP_REPORT.md) for open release checks and upcoming requirements.
