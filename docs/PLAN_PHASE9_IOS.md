# PLAN_PHASE9_IOS.md — Natywna aplikacja iOS (SwiftUI + Liquid Glass)

Plan wdrożenia natywnej aplikacji iOS dla **Recura** w katalogu `ios/` na gałęzi `feat/ios-app` (utworzonej z `feat/android-app`, aby od razu korzystać z backendowego callbacku OIDC `client=mobile` → `recura://auth/callback`).

---

## 1. Uzgodnione decyzje projektowe

| Obszar | Decyzja |
| :--- | :--- |
| **Platforma i SDK** | Natywny iOS (**Swift 6 + SwiftUI**), minimalna wersja **iOS 18.0** (wyłącznie **iPhone**, `TARGETED_DEVICE_FAMILY = 1`), budowane w **Xcode 27.3 / iOS 27.3 SDK**. |
| **Język wizualny** | **Warm Ledger Canvas + Liquid Glass Chrome**: warstwa treści zachowuje ciepłą paletę i zasady [`docs/BRAND.md`](./BRAND.md) (papier `#FAF8F4` / węgiel `#161513`, cienkie linie `1px`, neutralne kwoty wydatków, szmaragdowy akcent `#047857` / `#4CC38A`), a cała warstwa nawigacji i kontrolek (pływający `TabView`, toolbary, pigułki filtrów, floating `+`, sheety) używa natywnego **iOS 26 Liquid Glass** (`#available(iOS 26, *)`) z czystym fallbackiem Warm Ledger na iOS 18–25. |
| **Typografia** | 100% natywna typografia Apple: **SF Pro** dla interfejsu, **New York** (`.fontDesign(.serif)`) dla głównej kwoty miesięcznej i nagłówka marki, **SF Mono** (`.fontDesign(.monospaced)`) dla adresów URL / tokenów / błędów oraz `.monospacedDigit()` na wszystkich kwotach, datach i procentach. |
| **Zakres funkcji (v1)** | **Pełna parzystość 1:1 z Androidem i Webem**: Dashboard, CRUD subskrypcji (katalog 86 usług + okresy promocyjne), Kalendarz + Prognoza 12 mies. + iCal feed (z otwieraniem `webcal://` w Apple Calendar), Historia cen + *Lifetime Spend*, Kategorie, Metody płatności, Profil, Powiadomienia serwerowe (6 presetów webhooków + test), Tokeny API (PAT), Panel admina OIDC, Import/Eksport JSON/CSV, Reset hasła. |
| **Tryb offline** | **Offline-read (SwiftData)**: lokalny cache dla Dashboardu, subskrypcji, kategorii, metod płatności, kalendarza i prognozy (odświeżanie przy starcie i pull-to-refresh). Zapisy i ustawienia administracyjne wymagają sieci (zero zmian na backendzie). |
| **Auth i self-hosted** | E-mail/hasło + rejestracja + reset hasła + **OIDC w `ASWebAuthenticationSession`** (`?client=mobile` → `recura://auth/callback`). Domyślnie HTTPS; `NSAllowsLocalNetworking = true` w `Info.plist` + wyraźna zgoda użytkownika na `http://` wyłącznie dla sieci lokalnej (LAN / `localhost` / `.local`). Tokeny w **Keychain**, rotacja `RefreshToken` przez aktora i blokada **Face ID / Touch ID** (`LocalAuthentication`). |
| **Funkcje natywne iOS (v1)** | Lokalne przypomnienia (`UNUserNotificationCenter` + `BGAppRefreshTask` z lokalną tabelą idempotencji), **WidgetKit** (ekran główny `systemSmall` / `systemMedium` + ekran blokady `accessoryRectangular` / `accessoryInline` z **Privacy Mode**), adaptacyjna ikona aplikacji iOS (Light / Dark / Tinted / Liquid Glass). |
| **Struktura i zależności** | Czysty, natywny **`ios/Recura.xcodeproj`** (Xcode Synchronized Folders — bez XcodeGen/Tuist) i **zero zewnętrznych zależności SPM** (100% Apple SDK). Ikony katalogu `catalog/icons/*.svg` synchronizowane skryptem build-time do `Assets.xcassets` z wektorową kompilacją Xcode + fallback monogramu. |
| **Dystrybucja i CI** | Wyłącznie lokalne uruchamianie i testy w **Xcode** (Symulator + własny iPhone), konfiguracja Team ID i Bundle ID przez lokalny plik `ios/Config/Local.xcconfig` (gitignored). Bez dodatkowego joba iOS w GitHub Actions CI. |
| **Design przed kodem** | Wykonano eksplorację **11 ekranów Light/Dark + `DESIGN.md`** w Stitch: [Recura iOS Liquid Glass](https://stitch.google.com/projects/4807261326316515672) (Krok 9.0 — ukończony). |

---

## 2. Architektura i zasady (AGENTS.md + HIG iOS 26)

### 2.1. Zasady domenowe (krytyczne)
* **Finanse:** wyłącznie `Foundation.Decimal` (zakaz `Float` i `Double` w modelach, DTO, obliczeniach i wykresach wartości). Własny wrapper `DecimalNumber` dekodujący zarówno liczby JSON, jak i stringi bez pośredniej konwersji przez `Double`. Formatowanie wyłącznie przez `NumberFormatter` / `FormatStyle` z walutą ISO 4217 i `locale` użytkownika. Kwoty wydatków **zawsze neutralne** (tusz `#1E1D1B` / kość słoniowa `#EFE9DE`), nigdy zielone.
* **Daty:** własny typ wartościowy `CalendarDate` (`yyyy-MM-dd`, odpowiednik `DateOnly` z backendu — zero przesunięć strefy czasowej) dla dat rozliczeniowych (`nextBillingDate`, `billingAnchorDate`, `trialEndDate`, `promoEndsOn`, `chargeDate`) oraz `Date` (ISO-8601 UTC) dla znaczników audytu.
* **i18n:** 100% tekstów UI w `ios/Recura/Resources/Localizable.xcstrings` (String Catalog z pełnym pokryciem **EN** i **PL**). Brak tekstów wpisanych na sztywno w widokach SwiftUI.
* **Zasoby marki:** bazujemy na `branding/svg/recura-app-icon.svg` i `branding/svg/recura-mark.svg` (bez nadpisywania zasobów Web/Android).

### 2.2. Warstwa kompatybilności Liquid Glass (iOS 26+ / fallback iOS 18–25)
Aby uniknąć rozrzuconych bloków `#available(iOS 26, *)` w ekranach funkcji, wszystkie elementy „szklane” przechodzą przez jeden plik `DesignSystem/RecuraGlassModifiers.swift`:
* `recuraGlassSurface(in:tint:interactive:)` — na iOS 26+ używa `.glassEffect(.regular.tint(...).interactive(), in: shape)`, na iOS 18–25 używa powierzchni Warm Ledger (`surface` + ramka `1px hairline` + subtelny cień przy kontrolkach pływających).
* `recuraGlassButtonStyle(prominent:)` — na iOS 26+ używa `.buttonStyle(.glass)` / `.buttonStyle(.glassProminent)`, na iOS 18–25 klasyczny przycisk Warm Ledger.
* `recuraGlassContainer { ... }` — na iOS 26+ otacza grupy kontrolek w `GlassEffectContainer`, na iOS 18–25 zwraca czysty kontener.
* **Zasada HIG:** nigdy nie nakładamy Liquid Glass na wiersze przewijalnych list ani na siebie nawzajem — szkło służy wyłącznie warstwie nawigacji i pływających kontrolek (`TabView`, przyciski w `toolbar`, pigułki filtrów, przełącznik `Kalendarz | Prognoza`, floating `+`).

### 2.3. Struktura katalogów `ios/`

```text
ios/
├── Recura.xcodeproj/                 # Natywny projekt Xcode (Synchronized Folders)
├── Config/
│   ├── Base.xcconfig                 # Wspólne ustawienia (iOS 18.0, Swift 6, strict concurrency)
│   ├── Local.xcconfig.example        # Szablon DEVELOPMENT_TEAM, BUNDLE_ID, APP_GROUP_ID
│   └── Local.xcconfig                # Gitignored — lokalny podpis użytkownika w Xcode
├── scripts/
│   └── sync_catalog_icons.py         # Synchronizacja catalog/icons/*.svg -> Assets.xcassets/CatalogIcons
├── Recura/                           # Target główny aplikacji
│   ├── App/                          # RecuraApp.swift, AppContainer.swift, AppRouter.swift
│   ├── DesignSystem/                 # RecuraColors.swift, RecuraTypography.swift, RecuraGlassModifiers.swift, Components/
│   ├── Domain/                       # CalendarDate.swift, DecimalNumber.swift, MoneyFormatter.swift,
│   │                                 # ServerUrlValidator.swift, OidcCallbackParser.swift,
│   │                                 # SubscriptionFilter.swift, SubscriptionFormValidator.swift,
│   │                                 # SettingsValidators.swift, LocalReminderEvaluator.swift
│   ├── Data/
│   │   ├── Network/                  # RecuraAPIClient.swift, TokenRefreshCoordinator.swift, APIError.swift, DTOs/
│   │   ├── Persistence/              # SwiftData models (CacheModels.swift), RecuraModelContainer.swift
│   │   ├── Security/                 # KeychainStore.swift, BiometricAuthenticator.swift
│   │   └── Repositories/             # AuthRepository.swift, LedgerRepository.swift, SettingsRepository.swift
│   ├── Notifications/                # LocalReminderScheduler.swift, BackgroundRefreshManager.swift
│   ├── Features/
│   │   ├── Onboarding/               # ServerSetupView.swift, AuthView.swift, ForgotPasswordSheet.swift, BiometricLockView.swift
│   │   ├── Dashboard/                # DashboardView.swift, DashboardViewModel.swift, CategoryBreakdownChart.swift
│   │   ├── Subscriptions/            # SubscriptionsView.swift, SubscriptionDetailView.swift,
│   │   │                             # PriceHistoryChart.swift, SubscriptionFormView.swift, CatalogPickerView.swift
│   │   ├── Calendar/                 # CalendarForecastView.swift, MonthGridView.swift,
│   │   │                             # ForecastChartView.swift, ICalFeedSheet.swift
│   │   └── Settings/                 # SettingsHubView.swift, ProfileSettingsView.swift,
│   │                                 # CategoriesSettingsView.swift, PaymentMethodsSettingsView.swift,
│   │                                 # NotificationsSettingsView.swift, ApiTokensSettingsView.swift,
│   │                                 # OidcAdminSettingsView.swift, DataPortabilityView.swift
│   ├── Shared/                       # WidgetSnapshot.swift (współdzielony z RecuraWidgetExtension)
│   ├── Resources/                    # Localizable.xcstrings (EN/PL), Assets.xcassets (AppIcon + CatalogIcons)
│   └── Info.plist                    # URL scheme recura://, NSAllowsLocalNetworking, NSFaceIDUsageDescription, BGTaskSchedulerPermittedIdentifiers
├── RecuraWidget/                     # Target WidgetKit Extension
│   ├── RecuraWidgetBundle.swift
│   ├── UpcomingSpendWidget.swift     # Home (systemSmall, systemMedium) + Lock Screen (accessoryRectangular, accessoryInline)
│   └── Info.plist
└── RecuraTests/                      # Target testów jednostkowych (Swift Testing / XCTest)
    ├── CalendarDateAndDecimalTests.swift
    ├── ServerUrlAndOidcParserTests.swift
    ├── SubscriptionFilterAndFormValidatorTests.swift
    ├── TokenRefreshCoordinatorTests.swift
    ├── LocalReminderEvaluatorTests.swift
    └── ApiDecodingTests.swift
```

### 2.4. Konfiguracja podpisywania i App Groups (Personal Team vs Apple Developer)
* Domyślny `PRODUCT_BUNDLE_IDENTIFIER`: `io.github.mily260.recura` (oraz `io.github.mily260.recura.widget`).
* `WidgetSnapshotStore` próbuje zapisać zserializowany JSON migawki (miesięczny koszt, waluta, Privacy Mode, 3 najbliższe płatności) w kontenerze App Group (`group.io.github.mily260.recura`). Jeżeli build jest podpisany darmowym Personal Team bez uprawnienia App Group, aplikacja główna nie rzuca błędu (bezpieczny fallback na standardowy `UserDefaults.standard`), a po podaniu własnego Team ID w `Local.xcconfig` i włączeniu App Group w Xcode widget od razu odbiera bieżące dane.

---

## 3. Etapy wdrożenia (Vertical Slices)

Każdy krok kończy się czystą kompilacją i zielonymi testami w Xcode (`xcodebuild test`) przed przejściem dalej.

### Krok 9.0 — Eksploracja UI w Stitch (UKOŃCZONY)
* Wygenerowano `DESIGN.md` oraz **11 ekranów iOS Liquid Glass** (Light + Dark) w [Recura iOS Liquid Glass](https://stitch.google.com/projects/4807261326316515672): Pulpit (Jasny/Ciemny), Subskrypcje (Jasny/Ciemny), Szczegóły subskrypcji (Jasny/Ciemny), Kalendarz i prognoza (Jasny/Ciemny), Ustawienia (Jasny/Ciemny) oraz Połączenie i logowanie.

### Krok 9.1 — Szkielet projektu Xcode, Design System, Ikony i Nawigacja
* Utworzenie `ios/Recura.xcodeproj` (Synchronized Folders, targety `Recura`, `RecuraWidgetExtension`, `RecuraTests`), `Base.xcconfig`, `Local.xcconfig.example`, wpisów w `.gitignore` i celu `make check-ios` w `Makefile`.
* Skrypt `ios/scripts/sync_catalog_icons.py` konwertujący 86 plików z `catalog/icons/*.svg` do `Assets.xcassets/CatalogIcons/*.imageset` (`preserves-vector-representation`) + adaptacyjny `AppIcon.appiconset` (Light/Dark/Tinted/Glass z `branding/svg/recura-app-icon.svg`).
* Design System: `RecuraColors` (Warm Ledger Light/Dark + 3-stanowy przełącznik motywu), `RecuraTypography` (SF Pro + New York + SF Mono + `monospacedDigit`), `RecuraGlassModifiers` (natywny Liquid Glass iOS 26+ + fallback iOS 18–25), komponenty `MaskedMoneyText`, `ServiceIconView`, `StatusPill`, `HairlineDivider`.
* Powłoka 4-zakładkowa (`TabView`: `Pulpit`, `Subskrypcje`, `Kalendarz`, `Ustawienia`) z pływającym paskiem Liquid Glass i przyciskiem Privacy Mode / `+` w toolbarze, plus `Localizable.xcstrings` (EN/PL).

### Krok 9.2 — Warstwa sieci, Połączenie z serwerem, Auth, OIDC i Face ID
* Modele domenowe i walidatory: `CalendarDate`, `DecimalNumber`, `MoneyFormatter`, `ServerUrlValidator`, `OidcCallbackParser` + pełny pakiet testów jednostkowych (TDD).
* Klient HTTP (`URLSession` + `RecuraAPIClient`), obsługa RFC 7807 `ProblemDetails`, `KeychainStore`, jedno-lotny `actor TokenRefreshCoordinator` (atomowa rotacja `RefreshToken` + czyszczenie cache przy wylogowaniu / błędzie `401`).
* `Info.plist`: `CFBundleURLTypes` (`recura://`), `NSAllowsLocalNetworking = true`, `NSFaceIDUsageDescription`.
* Ekrany: `ServerSetupView` (`GET /api/v1/health` + `GET /api/v1/auth/config` + `GET /api/v1/auth/oidc/providers`), `AuthView` (logowanie, rejestracja, reset hasła `POST /api/v1/auth/forgot-password`, **OIDC przez `ASWebAuthenticationSession`** → `recura://auth/callback?oidc_code=...` → `POST /api/v1/auth/oidc/exchange`), oraz `BiometricLockView` (Face ID / Touch ID).

### Krok 9.3 — Cache SwiftData (offline-read), Dashboard, Lista i Szczegóły subskrypcji
* Modele `SwiftData` dla cache offline-read (`CachedDashboard`, `CachedSubscription`, `CachedCategory`, `CachedPaymentMethod`, `CachedPriceChange`) + baner trybu offline przy braku sieci i pull-to-refresh.
* **Dashboard (`DashboardView`):** główna kwota miesięczna w New York serif + suma roczna, pasek postępu `Zapłacono / Pozostało`, rozkład kategorii w **Swift Charts**, najbliższe płatności (7/30 dni), ostatnie podwyżki cen, globalny **Privacy Mode**.
* **Subskrypcje (`SubscriptionsView`):** pasek wyszukiwania (`.searchable`), pigułki filtrów Liquid Glass (status, kategoria, metoda płatności, waluta, sortowanie), plakietki promocji (`Promo`) i zmian cen (`+X%`), szybkie akcje kontekstowe (`.swipeActions`).
* **Szczegóły (`SubscriptionDetailView`):** *Lifetime Spend*, wykres **Swift Charts** historii cen (`GET /api/v1/subscriptions/{id}/price-history`), historia rekordów płatności, otwieranie `CancelUrl` w `SFSafariViewController`, Wstrzymaj/Wznów, Edytuj, Usuń z potwierdzeniem.

### Krok 9.4 — Pełny CRUD subskrypcji (Katalog 86 usług + Promocje), Kalendarz, Prognoza i iCal
* **Formularz subskrypcji (`SubscriptionFormView` + `CatalogPickerView`):** wyszukiwanie w `GET /api/v1/catalog` z lokalnymi ikonami wektorowymi, wybór planu sugerowanego, wszystkie cykle (`Day`/`Week`/`Month`/`Year` + interwał), `BillingAnchorDate`, `TrialEndDate`, sekcja **Okres promocyjny** (`PromoAmount`, `PromoEndsOn`), `NotifyDaysBefore`, `CancelUrl` + `SubscriptionFormValidator` (testy jednostkowe).
* **Kalendarz i Prognoza (`CalendarForecastView`):** pigułkowy przełącznik Liquid Glass (`Kalendarz` | `Prognoza 12 mies.`), nawigacja po miesiącach (`GET /api/v1/calendar?month=YYYY-MM`), siatka miesiąca z kropkami obciążeń i listą płatności wybranego dnia, 12-miesięczny wykres słupkowy **Swift Charts** (`GET /api/v1/forecast?months=12`).
* **Prywatny kanał iCal (`ICalFeedSheet`):** pobieranie statusu, tworzenie/rotacja i dezaktywacja tokena (`GET/POST/DELETE /api/v1/calendar/feed`), kopiowanie URL oraz przycisk **„Subskrybuj w Kalendarzu Apple”** (`webcal://`).

### Krok 9.5 — Pełna parzystość Ustawień (7 ekranów)
* **Hub Ustawień (`SettingsHubView`):** karta konta i serwera, przełącznik motywu (`System / Jasny / Ciemny`), przełączniki Face ID i lokalnych przypomnień, zmiana serwera, wylogowanie.
* **Profil (`ProfileSettingsView`):** waluta bazowa, strefa czasowa IANA, język (`pl`/`en`), godzina powiadomień (`PUT /api/v1/auth/me`).
* **Kategorie i Metody płatności (`CategoriesSettingsView`, `PaymentMethodsSettingsView`):** pełny CRUD + data ważności karty (`ExpiryMonth`/`ExpiryYear`).
* **Powiadomienia serwerowe (`NotificationsSettingsView`):** lista kanałów, konfiguracja SMTP / Webhook z **6 presetami** (`Generic`, `Discord`, `Ntfy`, `Gotify`, `Telegram`, `HomeAssistant`), zachowanie zamaskowanego tokena przy edycji oraz przycisk testowej wysyłki (`POST .../test`).
* **Tokeny API / PAT (`ApiTokensSettingsView`):** lista, tworzenie (`ReadOnly`/`ReadWrite`) z jednorazowym skopiowaniem sekretu `rec_...`, unieważnianie.
* **Panel Admina OIDC (`OidcAdminSettingsView`):** widoczny dla `user.isAdmin`, pełny CRUD dostawców OIDC (`GET/POST/PUT/DELETE /api/v1/admin/oidc/providers`) + podgląd callback URL.
* **Import i Eksport (`DataPortabilityView`):** eksport JSON i CSV (`subscriptions`, `payment-records`) przez natywny `.fileExporter` / `ShareLink` oraz import JSON (tryb Merge / Replace) przez `.fileImporter`.

### Krok 9.6 — Lokalne przypomnienia i WidgetKit (Home + Lock Screen)
* **Lokalne przypomnienia:** czysta logika `LocalReminderEvaluator` (testy jednostkowe — 1:1 z Androidem: odnowienia na `notifyDaysBefore` dni przed, koniec trialu `trialEndDate`, karta wygasająca w ciągu 30 dni), harmonogramowanie `UNUserNotificationCenter` z poszanowaniem lokalnej godziny `notifyTimeLocal`, idempotencja w `SwiftData` (`SentLocalReminder`) oraz odświeżanie w tle przez `BGAppRefreshTask`.
* **WidgetKit (`RecuraWidgetExtension`):**
  * `systemSmall` (kwota miesięczna w New York serif + najbliższa płatność),
  * `systemMedium` (kwota miesięczna + postęp miesiąca + 3 najbliższe płatności z ikonami katalogu),
  * `accessoryRectangular` i `accessoryInline` na ekranie blokady iPhone'a,
  * pełna obsługa **Privacy Mode** (maskowanie kwot) i renderingu Liquid Glass / Tinted na iOS 26+.

### Krok 9.7 — Quality Gate, Weryfikacja E2E w Symulatorze i Dokumentacja
* Pełny zestaw testów jednostkowych (`RecuraTests`): arytmetyka `Decimal`, `CalendarDate`, `ServerUrlValidator`, `OidcCallbackParser`, `SubscriptionFilter`, `SubscriptionFormValidator`, `TokenRefreshCoordinator`, `LocalReminderEvaluator`, dekodowanie wszystkich DTO API.
* Weryfikacja E2E w Symulatorze iOS (iOS 27.3 — Liquid Glass Light & Dark + opcjonalnie starszy runtime jeśli zainstalowany) przeciwko lokalnemu backendowi Recura w Dockerze (`docker compose -p recura-ios-smoke ...`), w tym flow OIDC, Face ID (Symulator: *Features → Face ID*), lokalne powiadomienia i widgety.
* Aktualizacja `README.md` o sekcję uruchamiania projektu `ios/Recura.xcodeproj` w Xcode (konfiguracja `Local.xcconfig`, symulator, fizyczny iPhone) oraz sprawdzenie `make check-ios`.

---

## 4. Pętla weryfikacji (Quality Gate dla iOS)

```bash
# 1. Weryfikacja spójności ikon katalogu
python3 ios/scripts/sync_catalog_icons.py --check

# 2. Build i testy jednostkowe na symulatorze iOS (bez podpisywania)
xcodebuild test \
  -project ios/Recura.xcodeproj \
  -scheme Recura \
  -destination 'platform=iOS Simulator,name=iPhone 16 Pro' \
  CODE_SIGNING_ALLOWED=NO

# 3. Dodatkowo pełna regresja backend + frontend jeśli ruszono pliki wspólne
make check
```
