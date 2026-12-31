<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./branding/svg/recura-logo-horizontal-dark.svg" />
    <source media="(prefers-color-scheme: light)" srcset="./branding/svg/recura-logo-horizontal-light.svg" />
    <img alt="Recura — Subscription Tracker" src="./branding/svg/recura-logo-horizontal-dark.svg" width="420" />
  </picture>
</p>

<p align="center">
  <strong>Self-hosted, privacy-first subscription and recurring expense tracker.</strong><br />
  Built with .NET 10, React PWA, PostgreSQL, native Android (Kotlin + Jetpack Compose), and native iOS (SwiftUI + Liquid Glass).
</p>

<p align="center">
  <img alt="Status" src="https://img.shields.io/badge/status-v1.0-00F5A0?style=flat-square" />
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10%20LTS-512BD4?style=flat-square&logo=dotnet" />
  <img alt="React + TypeScript" src="https://img.shields.io/badge/React-TypeScript%20PWA-61DAFB?style=flat-square&logo=react" />
  <img alt="PostgreSQL" src="https://img.shields.io/badge/PostgreSQL-17-4169E1?style=flat-square&logo=postgresql&logoColor=white" />
  <img alt="License" src="https://img.shields.io/badge/license-MIT-00F5A0?style=flat-square" />
</p>

---

## Why Recura?

**Recura** helps you stay ahead of recurring charges, free trials, and expiring payment cards without handing your financial data over to third-party SaaS platforms or linking your bank account.

- **Normalized Cost Insights:** Instantly see your true monthly and yearly burn rate across daily, weekly, monthly, quarterly, and annual billing cycles.
- **Smart Renewal & Trial Alerts:** Get notified before a free trial converts, a renewal hits, or a card expires via **Web Push (PWA)**, **SMTP E-mail**, or **Webhooks** (Discord, Telegram, ntfy, Gotify, Home Assistant).
- **Multi-Currency Support:** Track subscriptions in their original currency with automated daily exchange rate syncing and local caching.
- **Accurate Billing Math:** Built on exact decimal arithmetic (no floating-point errors) and anchor-date scheduling (handles the 31st-of-the-month and leap years properly).
- **Immutable Payment History:** Price hikes never rewrite your past spending; completed cycles are recorded as immutable snapshots.
- **Open Service Catalog:** Quickly add popular services using community-maintained JSON templates with direct cancellation links.
- **Privacy Mode & Data Portability:** Blur amounts with a single click and export/import your full data in JSON or CSV.
- **API-First & Mobile Ready:** Versioned REST API (`/api/v1`) with OpenAPI 3.1, JWT authentication, and sync-ready schemas built to power a future native Android app.

---

## Tech Stack

- **Backend:** C# / ASP.NET Core (.NET 10 LTS), Modular Monolith, Entity Framework Core, Built-in `BackgroundService` workers
- **Frontend:** React, TypeScript, Vite, Tailwind CSS, `vite-plugin-pwa`, `i18next` (`en`, `pl`)
- **Mobile (Android):** Native Kotlin + Jetpack Compose + Material 3 (`android/`, `minSdk 26`), Room offline-read cache, `WorkManager` local reminders, `Jetpack Glance` home widget, `BiometricPrompt`
- **Mobile (iOS):** Native Swift 6 + SwiftUI (`ios/Recura.xcodeproj`, iOS 18.0+, iPhone, zero 3rd-party SPM dependencies), Warm Ledger canvas + native iOS 26 Liquid Glass chrome, `SwiftData` offline-read cache, `Swift Charts`, `ASWebAuthenticationSession` OIDC, Face ID/Touch ID, `UNUserNotificationCenter` + `BGAppRefreshTask`, `WidgetKit` Home & Lock Screen widgets
- **Database:** PostgreSQL 17
- **Deployment:** Single multi-stage Docker image serving both the API and PWA + PostgreSQL via Docker Compose

---

## Self-Hosting Guide (v1.0)

### Quick Start

1. Clone the repository and copy the example environment file:

```bash
git clone https://github.com/your-username/recura.git
cd recura
cp .env.example .env
```

2. Edit `.env` and set strong random values for the required `POSTGRES_PASSWORD` and `JWT_SECRET` (e.g. `openssl rand -hex 32`). Optionally configure SMTP and Web Push keys.

3. Start Recura:

```bash
docker compose up -d
```

Recura binds to `127.0.0.1:8080` by default with automatic database migrations (`AUTO_MIGRATE=true`). Set `APP_BIND_ADDRESS=0.0.0.0` only when exposing it through a TLS reverse proxy or trusted LAN, and configure `ForwardedHeaders__KnownProxies__0` (single proxy IP) or `ForwardedHeaders__KnownIPNetworks__0` (CIDR subnet, e.g. Docker bridge network) so client IPs and HTTPS scheme are preserved. Check container health with `docker compose ps` (both `postgres` and `recura` include built-in healthchecks).

### Environment Variables

All variables mirror [`.env.example`](./.env.example) and [`docker-compose.yml`](./docker-compose.yml):

| Variable | Default | Description |
| :--- | :--- | :--- |
| `APP_BIND_ADDRESS` | `127.0.0.1` | Host interface bound to `APP_PORT`. Keep `127.0.0.1` for local/reverse-proxy setups. |
| `APP_PORT` | `8080` | Host port mapped to container port `8080`. |
| `ASPNETCORE_ENVIRONMENT` | `Production` | ASP.NET Core runtime environment. |
| `AUTO_MIGRATE` | `true` | Automatically applies pending EF Core database migrations on startup. |
| `ALLOW_REGISTRATION` | `true` | Enables public account registration. Set to `false` on private instances after creating your admin account (or pre-configuring `ADMIN_EMAIL`). |
| `ALLOW_LAN_HTTP_WEBHOOKS` | `false` | Allows plain HTTP webhook URLs for private LAN/Docker/loopback hosts only. HTTPS is allowed everywhere except cloud metadata endpoints. |
| `ForwardedHeaders__KnownProxies__0` | *(empty)* | Optional reverse proxy IP trusted for `X-Forwarded-For` / `X-Forwarded-Proto`. |
| `ForwardedHeaders__KnownIPNetworks__0` | *(empty)* | Optional reverse proxy CIDR subnet (e.g. `172.16.0.0/12`) trusted for `X-Forwarded-For` / `X-Forwarded-Proto`. |
| `ALLOWED_HOSTS` | `*` | Accepted `Host` headers (semicolon-separated). Set to your domain behind a reverse proxy. |
| `POSTGRES_DB` | `recura` | PostgreSQL database name. |
| `POSTGRES_USER` | `recura` | PostgreSQL username. |
| `POSTGRES_PASSWORD` | *(required)* | PostgreSQL password. Must be set in `.env` before starting Compose. |
| `POSTGRES_PORT` | `5432` | Loopback host port used only with `docker-compose.dev.yml` (`make dev-db` / `scripts/sandbox.sh`). Not exposed in production `docker-compose.yml`. |
| `JWT_SECRET` | *(required)* | Signing key for JWT access tokens (cryptographically random, >= 32 bytes, non-placeholder). Must be set in `.env`. |
| `JWT_ISSUER` | `recura` | Expected JWT issuer claim. |
| `JWT_AUDIENCE` | `recura` | Expected JWT audience claim. |
| `SMTP_HOST` | *(empty)* | Optional SMTP server hostname for e-mail notifications. |
| `SMTP_PORT` | `587` | SMTP server port. |
| `SMTP_USERNAME` | *(empty)* | SMTP authentication username. |
| `SMTP_PASSWORD` | *(empty)* | SMTP authentication password. |
| `SMTP_FROM` | *(empty)* | Sender e-mail address used for outgoing notifications. |
| `PUBLIC_BASE_URL` | *(empty)* | Public URL of the instance (e.g. `https://recura.example.com`). Together with SMTP it enables "Forgot password" e-mails and the absolute iCal feed URL. |
| `ADMIN_EMAIL` | *(empty)* | Optional e-mail address automatically granted administrator privileges (the first registered account is also an admin). |
| `ENCRYPTION_KEY` | *(empty)* | Optional key used to encrypt OIDC provider client secrets in the database (defaults to deriving a key from `JWT_SECRET`). |
| `SMTP_USE_SSL` | `false` | `true` for implicit TLS (port 465); `false` requires STARTTLS (port 587) with no plaintext fallback. |
| `WEBPUSH_SUBJECT` | *(empty)* | VAPID subject URI (e.g., `mailto:admin@example.com` in `.env.example`). |
| `WEBPUSH_PUBLIC_KEY` | *(empty)* | VAPID public key for browser/PWA Web Push notifications. |
| `WEBPUSH_PRIVATE_KEY` | *(empty)* | VAPID private key for browser/PWA Web Push notifications. |

### Updating & Backups

**Updating:**

```bash
# Rebuild and restart locally from this repository
git pull && docker compose up -d --build
```

No prebuilt registry image is published by CI yet, so updates are built locally from source.

With `AUTO_MIGRATE=true`, pending PostgreSQL schema migrations run automatically when the container starts.

**Backups & Restore:**

- **Per-user export/import (UI):** Open **Settings** to download a full **JSON** backup or **CSV** exports (subscriptions and payment records). JSON backups can be restored in **Merge** mode (safe default; reuses matching categories and payment methods) or **Replace** mode (replaces existing user data with the backup).
- **Database backup:** Back up the PostgreSQL `pgdata` volume with `docker compose exec postgres pg_dump -U recura recura > recura.sql` (substitute your configured `POSTGRES_USER` and `POSTGRES_DB`).

---

## Android App

The native Android client (`io.github.mily260.recura`, Android 8.0+) lives in [`android/`](./android) and mirrors the web UI in the **Warm Ledger** theme with offline-read caching, Chrome Custom Tabs OIDC sign-in (`recura://auth/callback`), biometric lock, local `WorkManager` reminders (no Google Play Services required), and a `Jetpack Glance` home-screen widget with Privacy Mode.

### Installing via GitHub Releases / Obtainium

Signed APKs (`recura-android-<version>.apk` + `SHA256SUMS.txt`) are published automatically by [`.github/workflows/android-release.yml`](./.github/workflows/android-release.yml) whenever an `android-v*` tag (e.g. `android-v1.0.0`) is pushed. You can track updates directly in [Obtainium](https://github.com/ImranR98/Obtainium) by pointing it at this repository.

To enable signed releases on your fork, configure these GitHub Actions secrets:

- `ANDROID_KEYSTORE_BASE64` — base64-encoded `.jks` signing keystore
- `ANDROID_KEYSTORE_PASSWORD` — keystore password
- `ANDROID_KEY_ALIAS` — signing key alias
- `ANDROID_KEY_PASSWORD` — key password

### Building Locally

Prerequisites: **JDK 21** and **Android SDK** (`platforms;android-36`, `build-tools;36.0.0`).

```bash
# Run unit tests, Android Lint, and build Debug APK
make check-android

# Build R8-minified Release APK (unsigned unless ANDROID_KEYSTORE_* env vars are set)
cd android && ./gradlew assembleRelease
```

---

## iOS App

The native iOS client (`io.github.mily260.recura`, iOS 18.0+, iPhone & adaptive **iPhone Duo**) lives in [`ios/`](./ios) with **zero external SwiftPM dependencies**. It pairs the **Warm Ledger** content canvas with native **iOS 26 Liquid Glass** navigation chrome (`.tabViewStyle(.sidebarAdaptable)`, gracefully falling back to flat Warm Ledger surfaces on iOS 18–25) and adapts seamlessly between classic/folded iPhones and unfolded **iPhone Duo** (`951×669 pt` 2-column Dashboard & Calendar+Forecast, Master-Detail Subscriptions & Settings with fold/unfold state continuity). It provides full 1:1 feature parity with Web & Android: offline-read `SwiftData` cache, `Swift Charts` (category breakdown, price history, 12-month forecast), `ASWebAuthenticationSession` OIDC (`recura://auth/callback`), Keychain JWT rotation, Face ID/Touch ID lock, private `webcal://` Apple Calendar subscription, idempotent local reminders (`UNUserNotificationCenter` + `BGAppRefreshTask`), and `WidgetKit` Home + Lock Screen widgets with Privacy Mode.

### Opening & Running in Xcode

1. Open `ios/Recura.xcodeproj` in Xcode (Xcode 26+ / iOS 26+ SDK recommended for Liquid Glass).
2. *(Optional for physical devices)* Copy `ios/Config/Local.xcconfig.example` to `ios/Config/Local.xcconfig` (gitignored) and set your `DEVELOPMENT_TEAM` (or select your Team in Xcode Signing & Capabilities).
3. Select the **Recura** scheme and any iPhone Simulator, then press **⌘R**.
4. When testing against a local Docker backend on your Mac, enter `http://localhost:8080` (or your mapped port) on the Server Setup screen and confirm the local-network HTTP consent toggle.

### Local Verification

```bash
# Verify catalog SVG icons are synced and run iOS Simulator unit tests
make check-ios

# Re-sync catalog/icons/*.svg into ios/Recura/Resources/Assets.xcassets after adding services
python3 ios/scripts/sync_catalog_icons.py
```

---

## Local Development

Prerequisites: **.NET 10 SDK**, **Node.js 22+**, and **Docker** (for PostgreSQL).

```bash
# Start PostgreSQL container and print backend/frontend dev commands
make dev

# Run the full quality gate (lint, format, typecheck, tests, build)
make check
```

---

## Documentation

All architectural decisions, domain rules, and implementation plans are versioned directly in the repository:

- [`docs/SPEC.md`](./docs/SPEC.md) — Functional specification (MVP & V2+ roadmap features)
- [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md) — System architecture, background workers, and Docker strategy
- [`docs/DATABASE.md`](./docs/DATABASE.md) — PostgreSQL ERD and table definitions
- [`docs/ROADMAP.md`](./docs/ROADMAP.md) — Phased implementation plan (Vertical Slices)
- [`docs/PLAN_PHASE8_ANDROID.md`](./docs/PLAN_PHASE8_ANDROID.md) — Native Android architecture and delivery plan
- [`docs/PLAN_PHASE9_IOS.md`](./docs/PLAN_PHASE9_IOS.md) — Native iOS (SwiftUI + Liquid Glass) architecture and delivery plan
- [`docs/PLAN_PHASE10_IPHONE_DUO.md`](./docs/PLAN_PHASE10_IPHONE_DUO.md) — Adaptive iPhone Duo (foldable) layout plan
- [`docs/BRAND.md`](./docs/BRAND.md) — Brand guidelines, color tokens, and asset map
- [`AGENTS.md`](./AGENTS.md) — Strict coding standards and AI agent workflow rules

---

## Contributing

Contributions are welcome! One of the easiest ways to help is by adding local or popular subscription templates to the open catalog in `catalog/services/*.json`.

Before opening a Pull Request, please make sure `make check` passes cleanly.

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](./LICENSE) file for details.
