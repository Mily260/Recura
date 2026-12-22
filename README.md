<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./branding/svg/recura-logo-horizontal-dark.svg" />
    <source media="(prefers-color-scheme: light)" srcset="./branding/svg/recura-logo-horizontal-light.svg" />
    <img alt="Recura — Subscription Tracker" src="./branding/svg/recura-logo-horizontal-dark.svg" width="420" />
  </picture>
</p>

<p align="center">
  <strong>Self-hosted, privacy-first subscription and recurring expense tracker.</strong><br />
  Built with .NET 10, React PWA, and PostgreSQL — designed for Web today and native Android tomorrow.
</p>

<p align="center">
  <img alt="Status" src="https://img.shields.io/badge/status-in%20development-00D2FF?style=flat-square" />
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10%20LTS-512BD4?style=flat-square&logo=dotnet" />
  <img alt="React + TypeScript" src="https://img.shields.io/badge/React-TypeScript%20PWA-61DAFB?style=flat-square&logo=react" />
  <img alt="PostgreSQL" src="https://img.shields.io/badge/PostgreSQL-17-4169E1?style=flat-square&logo=postgresql&logoColor=white" />
  <img alt="License" src="https://img.shields.io/badge/license-MIT-00F5A0?style=flat-square" />
</p>

---

## Why Recura?

**Recura** helps you stay ahead of recurring charges, free trials, and expiring payment cards without handing your financial data over to third-party SaaS platforms or linking your bank account.

- **Normalized Cost Insights:** Instantly see your true monthly and yearly burn rate across weekly, monthly, quarterly, and annual billing cycles.
- **Smart Renewal & Trial Alerts:** Get notified before a free trial converts or a renewal hits via **Web Push (PWA)**, **SMTP E-mail**, or **Webhooks** (Discord, Telegram, ntfy, Gotify, Home Assistant).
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
- **Database:** PostgreSQL
- **Deployment:** Single multi-stage Docker image serving both the API and PWA + PostgreSQL via Docker Compose

---

## Quick Start (Self-Hosting with Docker)

1. Clone the repository and copy the example environment file:

```bash
git clone https://github.com/your-username/recura.git
cd recura
cp .env.example .env
```

2. Edit `.env` to set your PostgreSQL password, JWT signing secret, and optional SMTP settings.

3. Start Recura:

```bash
docker compose up -d
```

The application will be available at `http://localhost:8080` (with automatic database migrations enabled by default via `AUTO_MIGRATE=true`).

---

## Local Development

Prerequisites: **.NET 10 SDK**, **Node.js 22+**, and **Docker** (for PostgreSQL).

```bash
# Start PostgreSQL and development servers
make dev

# Run the full quality gate (lint, typecheck, build, unit & integration tests)
make check
```

---

## Documentation

All architectural decisions, domain rules, and implementation plans are versioned directly in the repository:

- [`docs/SPEC.md`](./docs/SPEC.md) — Functional specification (MVP & V2+ roadmap features)
- [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md) — System architecture, background workers, and Docker strategy
- [`docs/DATABASE.md`](./docs/DATABASE.md) — PostgreSQL ERD and table definitions
- [`docs/ROADMAP.md`](./docs/ROADMAP.md) — Phased implementation plan (Vertical Slices)
- [`docs/BRAND.md`](./docs/BRAND.md) — Brand guidelines, color tokens, and asset map
- [`AGENTS.md`](./AGENTS.md) — Strict coding standards and AI agent workflow rules

---

## Contributing

Contributions are welcome! One of the easiest ways to help is by adding local or popular subscription templates to the open catalog in `catalog/services/*.json`.

Before opening a Pull Request, please make sure `make check` passes cleanly.

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](./LICENSE) file for details.