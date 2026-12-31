# ARCHITECTURE.md — Architektura Systemu (Recura)

## 1. Wzorzec architektoniczny
**Recura** jest zaprojektowana jako **Modularny Monolit** w ekosystemie .NET, z wyraźnym podziałem na warstwy i podejściem **API-First**. W produkcji backend ASP.NET Core serwuje zarówno REST API (`/api/v1/*`), jak i statyczne pliki zbudowanego frontendu React PWA z jednego kontenera Docker (`recura`).

```mermaid
graph TD
    subgraph Clients
        Web[Web / PWA - React + TS]
        Android[Przyszły Android - Kotlin]
    end

    subgraph Docker Container: Recura [.NET 10]
        API[ASP.NET Core REST API /api/v1]
        Static[Static Files Middleware - PWA]
        Domain[Domena i Serwisy Biznesowe]
        Worker[BackgroundService Scheduler]
        Catalog[Katalog Szablonów JSON]
    end

    subgraph External & Infra
        DB[(PostgreSQL)]
        FX[Zewnętrzne API Kursów Walut]
        Notif[SMTP / Web Push / Webhooks]
    end

    Web -->|REST + JWT| API
    Web -->|Static Assets| Static
    Android -->|REST + JWT| API
    API --> Domain
    Worker --> Domain
    Domain --> DB
    Domain --> Catalog
    Worker --> FX
    Worker --> Notif
```

---

## 2. Struktura katalogów repozytorium

```text
recura/
├── AGENTS.md                   # Instrukcje dla agenta AI
├── Makefile                    # Komendy pomocnicze (make check, make dev, make docker)
├── docker-compose.yml          # Uruchomienie produkcyjne (Recura + Postgres, bez portu DB na hoście)
├── docker-compose.dev.yml      # Nadpisanie lokalne udostępniające Postgres na 127.0.0.1:5432
├── docker-compose.sandbox.yml  # Nadpisanie sandboxa (Mailpit) używane przez scripts/sandbox.sh
├── Dockerfile                  # Multi-stage build (Node build -> .NET build -> .NET runtime)
├── catalog/                    # Otwarty katalog szablonów usług (JSON + ikony SVG)
│   ├── icons/
│   └── services/
├── docs/                       # Dokumentacja projektu (SPEC, ARCHITECTURE, DATABASE, ROADMAP)
├── src/
│   ├── Recura.Domain/          # Encje, Value Objects, Silnik dat i walut (zero zależności od EF/HTTP)
│   ├── Recura.Application/     # Przypadki użycia, DTO, walidatory (FluentValidation), interfejsy
│   ├── Recura.Infrastructure/  # EF Core (DbContext, migracje), klienci HTTP, SMTP, WebPush, Worker
│   ├── Recura.Api/             # Endpointy REST, konfiguracja JWT, OpenAPI, serwowanie SPA
│   └── Recura.Web/             # Frontend React + TypeScript + Vite + Tailwind + PWA
│       ├── src/
│       │   ├── api/            # Klient fetch i moduły API
│       │   ├── components/     # Komponenty UI
│       │   ├── features/       # Moduły (auth, dashboard, subscriptions, settings, analytics)
│       │   ├── locales/        # Pliki tłumaczeń (en.json, pl.json)
│       │   └── main.tsx
│       └── package.json
└── tests/
    └── Recura.Tests/           # Testy jednostkowe i integracyjne
```

---

## 3. Kluczowe decyzje techniczne

### 3.1. Kontrakt API (OpenAPI 3.1)
* Wszystkie endpointy znajdują się pod prefiksem `/api/v1/`.
* Backend automatycznie generuje dokumentację OpenAPI (`/openapi/v1.json`) oraz interaktywny podgląd (Scalar / Swagger UI) w trybie deweloperskim.
* Frontend generuje typy TypeScript bezpośrednio z `openapi/v1.json`, co eliminuje rozjazdy między backendem a UI. W przyszłości ten sam plik posłuży do wygenerowania klienta dla Androida.

### 3.2. Uwierzytelnianie i bezpieczeństwo
* **Hasła:** hashowane algorytmem `Argon2id`.
* **Tokeny:**
  * `Access Token` (JWT, krótki czas życia: 15 minut) przesyłany w nagłówku `Authorization: Bearer <token>`.
  * `Refresh Token` (losowy token kryptograficzny, czas życia: 30 dni) zapisywany jako hash w bazie danych (`RefreshTokens`), z obsługą rotacji tokenów i unieważniania przy wylogowaniu.
* Takie podejście działa identycznie i bezproblemowo zarówno dla SPA/PWA, jak i dla natywnej aplikacji Android.

### 3.3. Zadania w tle (`BackgroundService`)
Zamiast dokładać zewnętrzne kolejki (Redis/RabbitMQ), wykorzystujemy wbudowane w .NET `BackgroundService` z `PeriodicTimer`:
1. **`ExchangeRateSyncWorker`** (raz na 6–12 godzin): pobiera aktualne kursy walut z zewnętrznego API (np. Frankfurter/ECB) i aktualizuje tabelę `ExchangeRates`.
2. **`BillingCycleWorker`** (co godzinę):
   * Wyszukuje aktywne subskrypcje, dla których `NextBillingDate < Today (w strefie użytkownika)`.
   * Tworzy niezmienny rekord w `PaymentRecords` z kwotą i aktualnym kursem waluty.
   * Przelicza nową `NextBillingDate` na podstawie `BillingAnchorDate`.
   * Dla zakończonych `Trial` zmienia status (np. na `Active` lub `Paused` zależnie od konfiguracji).
3. **`NotificationWorker`** (co 15–30 minut):
   * Sprawdza subskrypcje zbliżające się do płatności / końca trialu oraz wygasające karty.
   * Weryfikuje, czy w strefie czasowej użytkownika wybiła jego preferowana godzina powiadomień.
   * Sprawdza `NotificationLogs` (idempotentność), wysyła powiadomienie przez skonfigurowane kanały i zapisuje log wysyłki.

### 3.4. Wdrożenie (Docker)
* `Dockerfile` realizuje **multi-stage build**:
  1. Etap 1 (`node:22-alpine`): buduje aplikację React PWA (`npm run build`).
  2. Etap 2 (`mcr.microsoft.com/dotnet/sdk:10.0`): buduje i publikuje backend .NET (`Recura.Api`).
  3. Etap 3 (`mcr.microsoft.com/dotnet/aspnet:10.0`): lekki obraz uruchomieniowy kopiujący binarki .NET, katalog `/catalog` oraz zbudowany frontend do `wwwroot/`.
* Przy starcie kontenera aplikacja może automatycznie uruchamiać zaległe migracje EF Core (sterowane zmienną `AUTO_MIGRATE=true`), co sprawia, że aktualizacja self-hosted sprowadza się do `git pull && docker compose up -d --build`.