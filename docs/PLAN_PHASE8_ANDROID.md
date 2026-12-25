# PLAN_PHASE8_ANDROID.md — Natywna aplikacja Android (Kotlin + Jetpack Compose)

Plan wdrożenia natywnej aplikacji Android dla **Recura** w gałęzi `feat/android-app` (utworzonej z `main` po zmergowaniu Fazy 7).

---

## 1. Uzgodnione decyzje projektowe

| Obszar | Decyzja |
| :--- | :--- |
| **Platforma i język** | Natywny Android: **Kotlin + Jetpack Compose + Material 3**, motyw **Warm Ledger** 1:1 z [`docs/BRAND.md`](./BRAND.md). |
| **Zakres funkcji (v1)** | **Pełna parzystość 1:1 z Web**: Dashboard, CRUD subskrypcji (katalog 86 usług + okresy promocyjne), Kalendarz + Prognoza 12 mies. + iCal feed, Historia cen + *Lifetime Spend*, Kategorie, Metody płatności, Profil, Powiadomienia (6 presetów webhooków), Tokeny API (PAT), Panel admina OIDC, Import/Eksport JSON/CSV, Reset hasła. |
| **Tryb offline** | **Offline-read**: lokalny cache **Room** dla Dashboardu, subskrypcji, kategorii, metod płatności i kalendarza (odświeżanie przy starcie i pull-to-refresh). Zapisy i ustawienia administracyjne wymagają sieci (zero nowego silnika `/sync` na backendzie). |
| **Auth i self-hosted** | E-mail/hasło + reset hasła + **OIDC w Chrome Custom Tabs** (rozszerzenie callbacku OIDC na backendzie o `client=mobile` → `recura://auth/callback`). Domyślnie HTTPS + wyraźna zgoda użytkownika i `network_security_config.xml` na HTTP wyłącznie dla sieci lokalnej (LAN / `localhost` / `10.0.2.2`). |
| **Funkcje natywne (v1)** | Lokalne przypomnienia (`WorkManager`: odnowienia, koniec trialu, wygasająca karta), Widget ekranu głównego (`Jetpack Glance` z Privacy Mode), opcjonalna blokada biometrią (`BiometricPrompt`). |
| **Design przed kodem** | Eksploracja kluczowych ekranów w **Stitch (`/explore-designs`)** na bazie `BRAND.md`, pozostałe ekrany ustawień bezpośrednio w Compose + Compose Preview. |
| **Build, testy i dystrybucja** | `applicationId = io.github.mily260.recura`, `minSdk = 26` (Android 8.0), `targetSdk = 36`, testy na emulatorze AVD w **Android Device Hub** (plus opcjonalnie fizyczny telefon po USB), podpisane **APK w GitHub Releases** (kompatybilne z Obtainium / F-Droid). |

---

## 2. Architektura i zasady (Ponytail + AGENTS.md)

* **Finanse:** wyłącznie `java.math.BigDecimal` (zakaz `Float`/`Double`), kwoty w neutralnym kolorze tuszu/kości słoniowej (`tabular-nums`), nigdy zielone.
* **Daty:** wyłącznie `java.time.LocalDate` i `java.time.Instant` (natywne od `minSdk = 26`).
* **i18n:** 100% tekstów w `res/values/strings.xml` (EN) i `res/values-pl/strings.xml` (PL).
* **Zasoby marki:** zachowujemy istniejące adaptacyjne ikony w `android/app/src/main/res/mipmap-*` oraz `drawable/ic_launcher*`.
* **Minimalny stack:** Compose BOM + Material 3 + Navigation Compose, OkHttp + Retrofit + `kotlinx.serialization`, Room (KSP), Preferences DataStore + wrapper na Android Keystore (`AES/GCM/NoPadding`), `WorkManager`, `Jetpack Glance`, `BiometricPrompt`, Coil 3 (`coil-svg`), ręczny `AppContainer` bez Hilt/Kapt boilerplate'u.

---

## 3. Etapy wdrożenia (Vertical Slices)

* **Krok 8.0:** Eksploracja 5 kluczowych ekranów (7 wariantów/ekranów) w Stitch na bazie `BRAND.md` (Warm Ledger Light/Dark) przed implementacją UI.
* **Krok 8.1:** Gałąź `feat/android-app`, weryfikacja SDK/AVD (`android-cli` / Device Hub), szkielet projektu Gradle (`io.github.mily260.recura`, `minSdk 26`, `targetSdk 36`), motyw Warm Ledger, nawigacja 4-zakładkowa, i18n EN/PL oraz backendowy deep-link `client=mobile` w `OidcAuthEndpoints.cs` + test integracyjny.
* **Krok 8.2:** Ekran adresu serwera (`/api/v1/health`, HTTPS/LAN HTTP), Auth (logowanie, rejestracja, reset hasła, OIDC w Chrome Custom Tabs), Android Keystore + rotacja `RefreshToken` + czyszczenie cache przy wylogowaniu, blokada biometrią.
* **Krok 8.3:** Room cache (offline-read), Dashboard (podsumowanie, kategorie, najbliższe 7/30d, Privacy Mode), Lista subskrypcji (wyszukiwanie, filtry, promocje, podwyżki) i Szczegóły (historia cen, *Lifetime Spend*, `CancelUrl`).
* **Krok 8.4:** Pełny CRUD subskrypcji (katalog 86 usług + ikony SVG + okresy promocyjne) oraz Kalendarz, Prognoza 12 mies. i kanał iCal.
* **Krok 8.5:** Pełna parzystość Ustawień: Profil, Kategorie, Metody płatności, Powiadomienia serwerowe (6 presetów webhooków + test), Tokeny API (PAT), Panel Admina OIDC, Import/Eksport JSON/CSV (SAF).
* **Krok 8.6:** Funkcje natywne: lokalne przypomnienia `WorkManager` (z lokalną tabelą idempotencji i `POST_NOTIFICATIONS`) oraz Widget `Jetpack Glance` w stylu Warm Ledger.
* **Krok 8.7:** Quality Gate (`./gradlew lintDebug testDebugUnitTest`), testy E2E na emulatorze w Android Device Hub przeciwko lokalnemu Dockerowi oraz GitHub Actions CI + podpisane APK w GitHub Releases.
