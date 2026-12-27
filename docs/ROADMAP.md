# ROADMAP.md — Plan Wdrożenia (Recura / Vertical Slices)

Plan jest podzielony na małe, niezależne etapy przystosowane do zlecania agentowi AI. Każdy krok musi kończyć się przejściem `make check` i działającym stanem repozytorium.

---

## Faza 0: Fundamenty i środowisko (Szkielet)
* **Krok 0.1:** Inicjalizacja solucji .NET 10 (`Recura.Domain`, `Recura.Application`, `Recura.Infrastructure`, `Recura.Api`, `Recura.Tests`) oraz projektu React + Vite + TypeScript + Tailwind w `src/Web`.
* **Krok 0.2:** Konfiguracja `docker-compose.yml` (PostgreSQL), `Makefile` (`make check`, `make dev`), linterów (`dotnet format`, ESLint, Prettier) oraz GitHub Actions CI.
* **Krok 0.3:** Podpięcie EF Core + Npgsql, inicjalna migracja dla tabeli `users` oraz konfiguracja generowania OpenAPI 3.1 + skryptu generującego typy TS na frontendzie.

## Faza 1: Silnik Domenowy (TDD — bez UI)
* **Krok 1.1:** Implementacja `BillingDateCalculator` (obsługa `Day`, `Week`, `Month`, `Year`, interwałów oraz pułapki 31. dnia miesiąca i 29 lutego) + pełny zestaw testów jednostkowych.
* **Krok 1.2:** Implementacja `CostNormalizer` (przeliczanie każdego cyklu na koszt miesięczny i roczny) oraz `CurrencyConverter` (na typie `decimal`) + testy jednostkowe.

## Faza 2: Uwierzytelnianie i Profil
* **Krok 2.1:** Backend Auth: rejestracja (z flagą `ALLOW_REGISTRATION`), logowanie (Argon2id), JWT Access Token + Refresh Token z rotacją, endpoint `/api/v1/auth/me` i edycja ustawień profilu.
* **Krok 2.2:** Frontend Auth: konfiguracja `i18next` (`pl.json`, `en.json`), ekrany logowania/rejestracji, obsługa odświeżania tokenu i ustawień profilu (waluta, strefa czasowa, język).

## Faza 3: Rdzeń MVP (Subskrypcje, Katalog, Dashboard)
* **Krok 3.1:** Migracje dla `categories`, `payment_methods`, `subscriptions` oraz pełne CRUD API z walidacją `FluentValidation` i domyślnym zestawem kategorii dla nowego użytkownika.
* **Krok 3.2:** Loader katalogu szablonów `/catalog/services/*.json` (na start 15–20 popularnych usług) + endpoint wyszukiwania `/api/v1/catalog`.
* **Krok 3.3:** Integracja z API kursów walut (ECB/Frankfurter) + `ExchangeRateSyncWorker` + tabela `exchange_rates`.
* **Krok 3.4:** Endpoint `/api/v1/dashboard` zwracający znormalizowane sumy (miesiąc/rok), wydatki w bieżącym miesiącu, rozkład kategorii i nadchodzące płatności (7/30 dni).
* **Krok 3.5:** Frontend: Dashboard z kartami podsumowania, wykresem kategorii, listą subskrypcji, trybem prywatności oraz formularzem dodawania (ręcznie lub z szablonu).

## Faza 4: Automatyzacja i Powiadomienia
* **Krok 4.1:** `BillingCycleWorker` — zamykanie minionych cykli, generowanie niezmiennych wpisów w `payment_records`, przesuwanie `next_billing_date`.
* **Krok 4.2:** System kanałów powiadomień (`notification_channels` + `notification_logs`) oraz `NotificationWorker` z obsługą stref czasowych i idempotentnością.
* **Krok 4.3:** Implementacja dostawców: SMTP (e-mail), generyczny Webhook (JSON POST) oraz Web Push (PWA).

## Faza 5: Eksport, PWA i Produkcja
* **Krok 5.1:** Eksport/Import JSON oraz eksport CSV (Backend + Frontend).
* **Krok 5.2:** Dopracowanie manifestu PWA, ikon, Service Workera i responsywności mobilnej.
* **Krok 5.3:** Multi-stage `Dockerfile` (jeden obraz łączący API i SPA), dokumentacja `README.md` z instrukcją `docker compose up -d` i publikacja v1.0 na GitHubie.

## Faza 6: Reset hasła, Kalendarz/Prognoza/iCal i Historia cen
Szczegółowy plan i decyzje projektowe: [`docs/PLAN_PHASE6.md`](./PLAN_PHASE6.md).
* **Krok 6.1:** Reset hasła przez jednorazowy link e-mail (`POST /api/v1/auth/forgot-password`, `POST /api/v1/auth/reset-password`, token SHA-256 w DB, `PUBLIC_BASE_URL` + SMTP, unieważnienie refresh tokenów, ekrany forgot/reset w UI).
* **Krok 6.2:** Widok kalendarza (`/calendar`), 12-miesięczna prognoza wydatków (`GET /api/v1/calendar`, `GET /api/v1/forecast`) oraz prywatny subskrybowalny kanał iCal z rotowanym tokenem (`GET/POST/DELETE /api/v1/calendar/feed`, `GET /api/v1/calendar/feed/{token}.ics`).
* **Krok 6.3:** Historia cen i wykrywanie podwyżek na bazie `payment_records` (`GET /api/v1/subscriptions/{id}/price-history`, `GET /api/v1/price-changes`), wykres cen + *Lifetime Spend* w modalu subskrypcji oraz plakietki zmian cen na liście i Dashboardzie.

## Faza 7: Okresy promocyjne, Presety powiadomień, Tokeny API (PAT) i OIDC/SSO
Szczegółowy plan i decyzje projektowe: [`docs/PLAN_PHASE7.md`](./PLAN_PHASE7.md).
* **Krok 7.1:** Okresy promocyjne subskrypcji (`PromoAmount`, `PromoEndsOn`, spójne `GetEffectiveAmount(onDate)` w Dashboardzie, Kalendarzu, Prognozie, `BillingCycleProcessor`, powiadomieniach i eksporcie/imporcie).
* **Krok 7.2:** Presety powiadomień dla kanału Webhook (`Generic`, `Discord`, `Ntfy`, `Gotify`, `Telegram`, `HomeAssistant`) wraz z UI i redakcją tokenów.
* **Krok 7.3:** Tokeny API / Personal Access Tokens (`rec_...`, zakresy `ReadOnly`/`ReadWrite`, hash SHA-256 w `api_tokens`, zarządzanie w Ustawieniach).
* **Krok 7.4:** Wielu providerów OIDC/SSO w bazie danych (PKCE + JWKS, automatyczne linkowanie po `email_verified=true`), rola administratora (`IsAdmin` dla pierwszego konta / `ADMIN_EMAIL`), szyfrowanie `ClientSecret` i panel konfiguracji OIDC w Ustawieniach.

## Faza 8: Natywna aplikacja Android (Kotlin + Jetpack Compose)
Szczegółowy plan i decyzje projektowe: [`docs/PLAN_PHASE8_ANDROID.md`](./PLAN_PHASE8_ANDROID.md).
* **Krok 8.0:** Eksploracja kluczowych ekranów mobilnych (Warm Ledger Light/Dark) w Stitch przed kodowaniem Compose.
* **Krok 8.1:** Szkielet projektu Gradle (`android/`, `io.github.mily260.recura`, `minSdk 26`, `targetSdk 36`), motyw Warm Ledger, nawigacja 4-zakładkowa, i18n EN/PL, środowisko `android-cli`/AVD oraz rozszerzenie callbacku OIDC o `client=mobile` (`recura://auth/callback`) na backendzie.
* **Krok 8.2:** Połączenie z serwerem self-hosted (`/api/v1/health`, HTTPS/LAN HTTP), logowanie (hasło, reset hasła, OIDC w Chrome Custom Tabs), Keystore + rotacja `RefreshToken` oraz blokada biometrią.
* **Krok 8.3:** Cache offline-read (Room), Dashboard (Privacy Mode, kategorie, najbliższe płatności), Lista i Szczegóły subskrypcji (historia cen, *Lifetime Spend*, `CancelUrl`).
* **Krok 8.4:** Pełny CRUD subskrypcji (katalog 86 usług + okresy promocyjne), Kalendarz, Prognoza 12 mies. i kanał iCal.
* **Krok 8.5:** Pełna parzystość Ustawień: Profil, Kategorie, Metody płatności, Powiadomienia (6 presetów webhooków), Tokeny API (PAT), Panel Admina OIDC i Import/Eksport JSON/CSV.
* **Krok 8.6:** Funkcje natywne: lokalne powiadomienia (`WorkManager` z idempotencją) i Widget ekranu głównego (`Jetpack Glance` z Privacy Mode).
* **Krok 8.7:** Testy jednostkowe/UI, weryfikacja E2E w Android Device Hub przeciwko Dockerowi oraz GitHub Actions CI + podpisane APK w GitHub Releases.

## Faza 9: Natywna aplikacja iOS (SwiftUI + Liquid Glass)
Szczegółowy plan i decyzje projektowe: [`docs/PLAN_PHASE9_IOS.md`](./PLAN_PHASE9_IOS.md).
* **Krok 9.0:** Eksploracja 11 ekranów iOS (Warm Ledger Canvas + Liquid Glass Chrome, Light/Dark + `DESIGN.md`) w Stitch przed kodowaniem SwiftUI — *ukończony*.
* **Krok 9.1:** Natywny projekt `ios/Recura.xcodeproj` (iOS 18.0+, iPhone, zero zależności SPM), skrypt synchronizacji 86 ikon SVG katalogu do `Assets.xcassets`, adaptacyjna ikona iOS, Design System (`RecuraGlassModifiers` dla iOS 26+ Liquid Glass i fallbacku iOS 18–25), nawigacja 4-zakładkowa i String Catalog EN/PL.
* **Krok 9.2:** Połączenie z serwerem self-hosted (`/api/v1/health`, HTTPS + `NSAllowsLocalNetworking` dla LAN HTTP), logowanie (hasło, rejestracja, reset hasła, OIDC przez `ASWebAuthenticationSession` → `recura://auth/callback`), Keychain + jedno-lotna rotacja `RefreshToken` oraz blokada Face ID / Touch ID.
* **Krok 9.3:** Cache offline-read (`SwiftData`), Dashboard (New York serif, Swift Charts kategorii, najbliższe 7/30d, Privacy Mode), Lista subskrypcji (wyszukiwanie, pigułki filtrów Liquid Glass, promocje, podwyżki) i Szczegóły (Swift Charts historii cen, *Lifetime Spend*, `CancelUrl`).
* **Krok 9.4:** Pełny CRUD subskrypcji (katalog 86 usług + okresy promocyjne), Kalendarz, Prognoza 12 mies. (Swift Charts) i prywatny kanał iCal (`webcal://`).
* **Krok 9.5:** Pełna parzystość Ustawień: Profil, Kategorie, Metody płatności, Powiadomienia serwerowe (6 presetów webhooków + test), Tokeny API (PAT), Panel Admina OIDC oraz Import/Eksport JSON/CSV (`.fileExporter` / `.fileImporter`).
* **Krok 9.6:** Funkcje natywne iOS: lokalne przypomnienia (`UNUserNotificationCenter` + `BGAppRefreshTask` z idempotencją) oraz `WidgetKit` (Home Screen `systemSmall`/`systemMedium` + Lock Screen z Privacy Mode).
* **Krok 9.7:** Testy jednostkowe (`RecuraTests`), lokalna weryfikacja E2E w Symulatorze iOS (Light/Dark Liquid Glass) przeciwko Dockerowi oraz aktualizacja `README.md` i `Makefile` (`make check-ios`).

## Faza 10: Adaptacja aplikacji iOS pod iPhone Duo (Foldable Adaptive Layout)
Szczegółowy plan i decyzje projektowe: [`docs/PLAN_PHASE10_IPHONE_DUO.md`](./PLAN_PHASE10_IPHONE_DUO.md).
* **Krok 10.0:** Eksploracja 4 ekranów rozłożonego iPhone Duo (`951 × 669`, Warm Ledger + Liquid Glass `.sidebarAdaptable`) w Stitch — *ukończony*.
* **Krok 10.1:** Odblokowanie orientacji poziomych (`Recura-Info.plist`, `UIRequiresFullScreen = false`), nawigacja `.tabViewStyle(.sidebarAdaptable)` oraz wspólny stan selekcji (`AdaptiveSelectionState`) zachowujący otwarty ekran przy składaniu/rozkładaniu.
* **Krok 10.2:** Dwukolumnowy `DashboardView` omijający linię zgięcia, zwarty ekran zewnętrzny (`466 × 678 pt`) oraz `NavigationSplitView` Master-Detail dla `SubscriptionsView` + `SubscriptionDetailView`.
* **Krok 10.3:** Dwukolumnowy `CalendarForecastView` (siatka miesiąca obok obciążeń dnia i prognozy 12 mies.), `NavigationSplitView` Master-Detail dla `SettingsHubView` oraz wyśrodkowanie Onboarding/Formularzy (`maxWidth: 520`).
* **Krok 10.4:** Weryfikacja `xcodebuild test` na symulatorach `iPhone 18 Pro` oraz `iPhone Duo`, test ręczny składania/rozkładania (Light/Dark + Touch ID) i aktualizacja `README.md`.

