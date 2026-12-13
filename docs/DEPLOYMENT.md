# Deployment Topology & Strategy — Greenart Properties

> [!CAUTION]
> **No Cloud Resources or Accounts Have Been Purchased.**
> All provider recommendations, account names, and cost projections below represent future architectural options. No production resources may be provisioned or billed without explicit client authorization and payment.

---

## 1. Planned Deployment Architecture

```text
                               +------------------------------------+
                               |     DNS: greenart.group            |
                               |     (Registration Pending Email)   |
                               +------------------------------------+
                                                  |
                        +-------------------------+-------------------------+
                        |                                                   |
                        v                                                   v
         +-----------------------------+                     +-----------------------------+
         |     Admin Web Frontend      |                     |      Backend API Service    |
         |     (Static SPA on CDN)     |                     |     (.NET 8 Docker Container)|
         |     e.g., admin.greenart.   |                     |     e.g., api.greenart.group|
         |     group                   |                     |                             |
         +-----------------------------+                     +-----------------------------+
                                                                            |
                                                                            | Internal VPC / SSL
                                                                            v
                                                             +-----------------------------+
                                                             |   Managed PostgreSQL DB     |
                                                             |   PostGIS 3.4 Enabled       |
                                                             |   Daily Automated Backups   |
                                                             +-----------------------------+

         +-----------------------------+
         |     Customer Mobile App     |
         |    (React Native / Expo)    |
         |    Android APK / App Store  |
         +-----------------------------+
```

---

## 2. Environment Matrix

| Environment | Purpose | Database | API URL | Frontend URL |
| :--- | :--- | :--- | :--- | :--- |
| **Local Development** | Engineering & feature validation | Local Docker PostGIS (`localhost:5432`) | `http://localhost:5000` | `http://localhost:5173` |
| **Staging / UAT** | Pre-release validation & pilot testing | Isolated managed PostgreSQL | `https://api-staging.greenart.group` | `https://admin-staging.greenart.group` |
| **Production** | Live end-user service | High-availability PostGIS instance | `https://api.greenart.group` | `https://admin.greenart.group` |

---

## 3. Potential Hosting Providers & Evaluation

| Component | Architecture Option A (Fully Managed Cloud) | Architecture Option B (Self-Hosted VPS) | Status |
| :--- | :--- | :--- | :--- |
| **Backend API** | Azure App Service / AWS App Runner | Docker container on Hetzner / DigitalOcean | Undecided |
| **Database** | Azure Database for PostgreSQL / Neon PostGIS | Dedicated PostgreSQL + PostGIS container | Undecided |
| **Admin Web** | Cloudflare Pages / AWS S3 + CloudFront | Nginx static container on VPS | Undecided |
| **Domain & DNS** | Cloudflare DNS / Namecheap | Cloudflare DNS | Pending Email & Payment |

---

## 4. Release & CI/CD Checklist (Future)

1. Run automated unit and integration tests (`tests/backend/`).
2. Verify the target database and backup. For existing deployments, apply the additive SQL files under `database/migrations/` in order before starting the API. `003_title_documents.sql` creates the private Title Vault table. The API role needs SELECT, INSERT and UPDATE on that table. When a separate role owns the schema, grant these privileges only to the API role.
3. Validate spatial GIST indexes are active on `LandPriceRecords`.
4. Run security dependency audit (`dotnet list package --vulnerable`, `npm audit`).
5. Ensure environment variables and secrets are populated in target host.

---

## 5. Required Environment Variable Specifications (Names Only — No Secrets)

### 5.1 Render Cloud Service (Backend .NET 8 Web API)
Configure these in the Render Dashboard under **Environment**:

| Variable Name | Required | Purpose |
| :--- | :--- | :--- |
| `ASPNETCORE_ENVIRONMENT` | Yes | Set to `Production`. Prevents demo seeding and swagger leaks. |
| `PORT` | Auto | Render sets this automatically (e.g. `10000`); ASP.NET Core binds to `0.0.0.0:${PORT}`. |
| `DATABASE_URL` | Yes | Managed PostGIS PostgreSQL connection URI (`postgresql://...`). |
| `JWT_SECRET_KEY` | Yes | Cryptographic key (>= 32 characters) for signing authentication tokens. |
| `JWT_ISSUER` | Yes | JWT issuer domain (e.g. `greenart.group`). |
| `JWT_AUDIENCE` | Yes | JWT audience identifier (e.g. `greenart-clients`). |
| `GOOGLE_MAPS_API_KEY` | For Google Maps features | Backend key for geocoding and Places. Use a separate restricted key from any browser or WebView key. |
| `GOOGLE_PLACES_API_KEY` | Optional | Server key for Places API (New), overriding the shared key for autocomplete, details and amenities. |
| `GEOCODING_API_KEY` | Optional | Server key for forward and reverse geocoding. Overrides the shared key for these requests. |
| `OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, `TAVILY_API_KEY` | By configured provider | Store each configured provider credential in the backend host’s environment. |
| `SMTP_HOST` | Optional | SMTP mail host (e.g. `smtp.gmail.com`). |
| `SMTP_PORT` | Optional | SMTP mail port (e.g. `587`). |
| `SMTP_ENABLE_SSL` | Optional | `true` or `false`. |
| `SMTP_USERNAME` | Optional | Workspace / Gmail user for sending transactional OTPs. |
| `SMTP_PASSWORD` | Optional | 16-character Google App Password. |
| `SMTP_FROM_EMAIL` | Optional | Sender email address. |
| `SMTP_FROM_NAME` | Optional | Sender display name (e.g. `"Greenart Properties"`). |
| `ALLOWED_CORS_ORIGINS` | Yes | Comma-separated allowed origins (e.g. `https://admin.greenart.group`). |

### 5.2 Expo Application Services (EAS Build — Mobile Application)
Configure these in the Expo dashboard. Expo includes values with the `EXPO_PUBLIC_` prefix in the application bundle.

| Variable Name | Required | Purpose |
| :--- | :--- | :--- |
| `EXPO_PUBLIC_API_URL` | Yes | HTTPS endpoint of the deployed backend (e.g. `https://greenartapp-1.onrender.com/api/v1`). |
| `EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY` | Optional | Referrer-restricted Maps JavaScript key for mobile web. |
| `EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY` | Optional | Dedicated referrer-restricted Maps JavaScript key for the native WebView. The map falls back to Leaflet. |
| `EXPO_PUBLIC_MAP_PROVIDER` | No | Default `google` or `osm`. |

> [!CAUTION]
> Keep provider keys, database credentials and signing secrets in the backend environment. Administrators authenticate through their account and an HTTP-only refresh cookie. Use HTTPS API addresses and set explicit browser origins in `ALLOWED_CORS_ORIGINS`.

### 5.3 Admin Web (Vercel / Cloudflare Pages)
Configure these under **Environment Variables**:

| Variable Name | Required | Purpose |
| :--- | :--- | :--- |
| `VITE_API_BASE_URL` | Yes | HTTPS endpoint of the deployed backend API (`https://greenartapp-1.onrender.com/api/v1`). |
| `VITE_GOOGLE_MAPS_WEB_KEY` | Optional | Referrer-restricted Maps JavaScript key for the admin portal. The map falls back to Leaflet. |

