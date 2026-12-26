# PLAN_WWW.md — Statyczna strona WWW dla Recura (`www/`)

Plan zaprojektowania i wdrożenia lekkiej, dwujęzycznej statycznej witryny projektu **Recura** w katalogu `www/`. Dokument zbiera decyzje z wywiadu projektowego i jest punktem wyjścia przed eksploracją wariantów w Stitch oraz implementacją czystego HTML/CSS/JS.

---

## 1. Uzgodnione decyzje projektowe

| Obszar | Decyzja |
| :--- | :--- |
| **Typ witryny (`design-taste-frontend`)** | `page-type: software`, `site-kind: software`. |
| **Odbiorca i główne CTA** | **Self-hosterzy i użytkownicy open-source.** Główne CTA: szybki start w Dockerze + link do repozytorium GitHub (`https://github.com/Mily260/Recura`). Poboczne CTA: pobranie APK Androida (GitHub Releases / Obtainium). |
| **Języki** | **Dwujęzyczna: EN (domyślny, `/`) + PL (`/pl/`)**, prosty przełącznik języka między odpowiadającymi sobie stronami (`/` ↔ `/pl/`, `/docs/` ↔ `/pl/docs/`). Zero tłumaczeń w JS — czyste statyczne pliki HTML pod SEO i działanie bez JS. |
| **Zakres i podstrony** | **4 statyczne strony:**<br>• `www/index.html` (EN Landing)<br>• `www/docs/index.html` (EN Docs)<br>• `www/pl/index.html` (PL Landing)<br>• `www/pl/docs/index.html` (PL Docs) |
| **Stack techniczny** | **Czysty HTML + CSS + minimalny JS** — zero build stepu, zero `node_modules`, zero bundlerów. Gotowe na GitHub Pages, Cloudflare Pages, Netlify lub zwykły Nginx. |
| **Ścieżki i hosting** | **Wyłącznie ścieżki względne** (`./assets/...`, `../assets/...`), dzięki czemu strona działa zarówno pod domeną główną, jak i w podkatalogu (np. `/Recura/`). Domenę kanoniczną (`og:url`, `canonical`) zostawiamy jako konfigurację do uzupełnienia przed publikacją. |
| **Kierunek wizualny i motyw** | **Warm Ledger — ciemny domyślnie** (węgiel `#161513`, powierzchnie `#1C1A18`/`#1E1C1A`, kość słoniowa `#EFE9DE`, szmaragdowy akcent `#4CC38A`), z opcjonalnym przełącznikiem do **jasnego Warm Ledger** (`#FAF8F4` papier, `#1E1D1B` tusz, `#047857` szmaragd) przez natywne `color-scheme` i `light-dark()`. Pełna zgodność z [`docs/BRAND.md`](./BRAND.md). |
| **Typografia (100% self-hosted)** | Lokalne pliki `.woff2` (`latin` + `latin-ext` z `src/Recura.Web/node_modules/@fontsource-variable/`): **Newsreader Variable** (nagłówki + główna kwota), **DM Sans Variable** (interfejs, tabele, `tabular-nums`), **JetBrains Mono Variable** (Docker Compose, `.env`, URL-e). Zero Google Fonts / zewnętrznych CDN. |
| **Wizualizacja produktu** | **Żywy mockup UI w HTML/CSS (`app-frame`)** wiernie oddający Dashboard Recura z prawdziwymi ikonami SVG z `catalog/icons/` oraz działającymi lokalnie kontrolkami: **Tryb prywatności** (rozmycie kwot), przełącznik **waluty (`EUR` / `PLN` / `USD`)** oraz podgląd katalogu / powiadomień. |
| **Platformy mobilne** | **Web PWA + Android** (signed APK przez GitHub Releases / Obtainium) jako główne i gotowe do użycia. **iOS** prezentowany uczciwie jako natywna aplikacja **w przygotowaniu / źródła w repo** (`ios/`, SwiftUI + SwiftData + WidgetKit) — bez fałszywych przycisków App Store. |
| **Proces realizacji** | 1. Zatwierdzenie niniejszego planu → 2. Eksploracja **2–3 wariantów Hero / Landing** w **Stitch** (Desktop `1440×900` + Mobile `390×844`) → 3. Budowa czystego HTML/CSS/JS w `www/` + weryfikacja wizualna. |

---

## 2. Struktura katalogu `www/`

```text
www/
├── index.html                  # EN — Landing page
├── docs/
│   └── index.html              # EN — Self-hosting Docs (Docker, .env, backup, FAQ)
├── pl/
│   ├── index.html              # PL — Landing page
│   └── docs/
│       └── index.html          # PL — Dokumentacja self-hosting
└── assets/
    ├── css/
    │   └── styles.css          # Wspólne tokeny Warm Ledger (dark default + light), layout, komponenty
    ├── js/
    │   └── app.js              # Minimalny JS (~100 linii): motyw, tryb prywatności, przełącznik walut/katalogu, kopiowanie kodu
    ├── fonts/                  # Skopiowane .woff2 (Newsreader, DM Sans, JetBrains Mono — latin + latin-ext)
    ├── brand/                  # Kopie SVG z branding/svg/ (mark, wordmark, favicon) + og-social-preview.png
    └── icons/                  # Wybrane prawdziwe ikony SVG z catalog/icons/ (np. 12–16 popularnych usług)
```

Zasady:
* **Nie modyfikujemy** istniejących zasobów w `src/Recura.Web/public/`, `branding/` ani `catalog/`. Do `www/assets/` trafiają wyłącznie kopie potrzebnych plików (zero ciężkich katalogów typu pełne `png/`).
* Brak jakiegokolwiek pliku `package.json`, `vite.config.ts` czy `tailwind.config.*` w `www/`.

---

## 3. Plan sekcji — Landing page (`/` oraz `/pl/`)

Zgodnie z zasadami `design-taste-frontend` (jedna sekcja na ekran, równe lewe i prawe krawędzie kontenera, brak podpisów pod grafikami, zero wymyślonych opinii/użytkowników/statystyk, brak fioletu i gradientów tła, neutralne kolory kwot):

1. **Nawigacja (sticky, bez `backdrop-filter`)**
   * Znak Recura (`R` + wordmark) po lewej.
   * Linki: `Features` / `Funkcje`, `Quick Start`, `Mobile`, `Docs` / `Dokumentacja`.
   * Kontrolki po prawej: przełącznik języka (`EN / PL`), 3-stanowy lub 2-stanowy przełącznik motywu (`Dark / Light / System`), przycisk `GitHub`.
   * Na mobile: prosty drawer / pełnoekranowe menu z celami dotykowymi ≥ `44 × 44 px`.
2. **Hero (1 ekran `1440×900`)**
   * Krótka etykieta: `Self-hosted · MIT License · v1.0`.
   * Nagłówek (`Newsreader`, H1): mówi jasno co to jest i dla kogo (np. *„Track every subscription. Own the ledger.”* / *„Śledź każdą subskrypcję. Zachowaj kontrolę.”*).
   * Podtytuł + **1 twardy fakt** (np. *„Single Docker Compose stack with .NET 10, PostgreSQL 17, and 86 ready service templates — no bank linking, no cloud account.”*).
   * **2 akcje (max):** główna (`Deploy with Docker` → kotwica `#quickstart`), poboczna (`View on GitHub`).
   * **Prawa/główna część (`app-frame`):** żywy HTML/CSS mockup Dashboardu Recura (miesięczna i roczna kwota w neutralnym kolorze `ivory`/`ink`, lista najbliższych płatności z prawdziwymi ikonami SVG, wskaźnik okresu promocyjnego/triale, pasek kategorii). Na dole mockupu/nagłówka dyskretne działające kontrolki: **Privacy Mode** (rozmywa kwoty jednym kliknięciem) oraz **EUR / PLN / USD**.
3. **Dlaczego Recura / Kluczowe możliwości (`#features`, 1 ekran)**
   * Układ siatki księgi (linie `1px hairline`, bez zagnieżdżonych kart i cieni) pokazujący realne przewagi z kodu:
     * **Exact billing math** — typ `decimal`, kotwica daty (`BillingAnchorDate`: 31 sty → 28/29 lut → 31 mar).
     * **Immutable payment history** — zmiana ceny nie nadpisuje przeszłych rekordów.
     * **Multi-currency** — automatyczna synchronizacja kursów (ECB / Frankfurter) i lokalny cache.
     * **86-service open catalog** — szablony JSON z bezpośrednimi linkami do anulowania.
     * **Calendar, 12-month forecast & iCal** — prywatny feed `.ics` z rotowanym tokenem.
     * **Promo periods & PAT / OIDC** — okresy promocyjne, tokeny API (`rec_...`), logowanie SSO z PKCE.
4. **Powiadomienia i architektura prywatności (1 ekran)**
   * Prosty, czysty schemat HTML/CSS (hub → kanały): jedna instancja Recura wysyła idempotentne alerty (para `SubscriptionId + TargetBillingDate + Channel`) do **Web Push (PWA)**, **SMTP e-mail** oraz **6 presetów webhooków** (Discord, Telegram, ntfy, Gotify, Home Assistant, Generic JSON).
   * Obok 3 twarde gwarancje bezpieczeństwa (SSRF block na metadane chmury, blokada plain HTTP bez jawnej flagi LAN, Argon2id + szyfrowane sekrety OIDC).
5. **Katalog 86 usług (1 ekran)**
   * Wąska siatka / pas prawdziwych ikon SVG z `catalog/icons/` (np. Spotify, Netflix, GitHub, 1Password, Bitwarden, iCloud, ChatGPT, Claude, Cloudflare, Adobe, Allegro Smart, YouTube…) + prosty filtr/przełącznik kategorii bez ciężkich bibliotek.
   * Link do `catalog/services/` na GitHubie (wkład społeczności: dodanie własnego szablonu JSON).
6. **Quick Start — Docker Compose (`#quickstart`, 1 ekran)**
   * Minimalistyczny blok terminala (`JetBrains Mono`) z przyciskiem **Copy** i 3 krokami z `README.md`:
     1. `git clone` + `cp .env.example .env`
     2. wygenerowanie `POSTGRES_PASSWORD` i `JWT_SECRET` (`openssl rand -hex 32`)
     3. `docker compose up -d` (nasłuchuje domyślnie na `127.0.0.1:8080`, `AUTO_MIGRATE=true`).
   * Link: `Read full self-hosting docs →` (`./docs/` lub `./pl/docs/`).
7. **Aplikacje: Web PWA, Android, iOS (`#mobile`, 1 ekran)**
   * Trzy równe kolumny księgowe (`1px` podziały):
     * **Web / PWA** (dostępne): React + TS + Web Push + Privacy Mode.
     * **Android** (dostępne — CTA: *GitHub Releases / Obtainium*): Kotlin + Jetpack Compose, Room offline-read, `WorkManager` (bez Google Play Services), widget `Jetpack Glance`, blokada biometryczna.
     * **iOS** (etykieta: *In development · Source in repo*): SwiftUI + SwiftData, natywny styl Liquid Glass, `WidgetKit`, `UNUserNotificationCenter`, Face ID / Touch ID.
8. **Zamknięcie i stopka**
   * Krótka linia końcowa z CTA (`Deploy with Docker` / `Star on GitHub`).
   * Kolumny linków: Product, Docs, Community/Repo, License (MIT). Jedna dyskretna linia z informacją o zasobach.

---

## 4. Plan podstrony Docs (`/docs/` i `/pl/docs/`)

Prosta, czytelna dwukolumnowa strona dokumentacji (boczny spis treści na desktopie, rozwijany `<details>` na mobile), z treścią zsynchronizowaną z `README.md` i `.env.example`:

1. **Wymagania i szybki start** (Docker + Docker Compose, `127.0.0.1:8080` domyślnie).
2. **Reverse proxy i TLS** (`APP_BIND_ADDRESS=0.0.0.0`, `ForwardedHeaders__KnownProxies__0`, `PUBLIC_BASE_URL`).
3. **Referencja zmiennych środowiskowych** (czytelna responsywna tabela wszystkich kluczy z `.env.example`, z podziałem na: Core/DB, Auth/Security, SMTP, Web Push, OIDC/Admin).
4. **Aktualizacje i kopie zapasowe** (`docker compose pull` / `--build`, eksport/import JSON Merge vs Replace, CSV, `pg_dump`).
5. **Android & Obtainium** (instalacja podpisanego APK, weryfikacja `SHA256SUMS.txt`, połączenie z lokalnym/HTTPS serwerem).
6. **Bezpieczeństwo i webhooki** (`ALLOW_LAN_HTTP_WEBHOOKS`, blokada adresów metadanych chmury, rotacja tokenów PAT/iCal).
7. **FAQ** (natywne elementy `<details>` / `<summary>` — zero JS).

---

## 5. Nowoczesne wzorce HTML/CSS/JS i wymagania jakości

* **Motyw (Dark default + Light):** `<meta name="color-scheme" content="dark light">`, zmienne z `light-dark()` oraz `data-theme="dark|light"` ustawiane **synchronicznie** w małym skrypcie `<head>` (brak błysku FOUC przy odświeżaniu).
* **Dostępność (WCAG):** skip link (`Skip to content`), logiczna hierarchia nagłówków (`h1` → `h2` → `h3`), kontrast tekstu ≥ 4.5:1 w obu motywach, widoczny `:focus-visible`, `prefers-reduced-motion: reduce`, cele dotykowe ≥ `44 × 44 px` na `pointer: coarse`, `aria-label` na ikonach i przyciskach przełączników.
* **Bezpieczeństwo i prywatność:** zero zewnętrznych trackerów, zero fontów/skryptów CDN, brak niepotrzebnych ciasteczek (tylko `localStorage` dla wybranego motywu).
* **Wydajność:** samo-hostowane zmienne fonty w `.woff2` (`font-display: swap`), lekkie wektorowe SVG zamiast dużych PNG, zero bibliotek JS, natywne `loading="lazy"` dla elementów poza pierwszym ekranem.
* **Wzorce z `AGENTS.md` / `BRAND.md`:** kwoty wydatków **zawsze neutralne** (`#EFE9DE` / `#1E1D1B`), nigdy zielone; brak `backdrop-filter`, pływających docków-pigułek, gradientów tła i efektów glow.

---

## 6. Kolejne kroki

1. **Eksploracja w Stitch (`explore-designs`):** przygotować 3 wyraźnie różne warianty kompozycji Hero / Landing page (Dark-default Warm Ledger, `1440×900` desktop + podgląd mobile `390×844`) i porównać obok siebie przed kodowaniem.
   * Oś różnicowania wariantów: **układ Hero i gęstość informacji** (np. A: klasyczny split tekst + duży `app-frame`, B: editorial wyśrodkowany nagłówek + szeroki panoramiczny `app-frame` pod spodem, C: surowy układ księgi z boczną kolumną faktów i kompaktowym `app-frame`).
2. **Wybór kierunku** i ewentualna drobna korekta w Stitch (`edit-design`).
3. **Implementacja `www/`**:
   * Skopiowanie wybranych `.woff2`, zasobów marki i ikon SVG z repozytorium do `www/assets/`.
   * Utworzenie `styles.css`, `app.js` oraz 4 plików HTML (`index.html`, `docs/index.html`, `pl/index.html`, `pl/docs/index.html`).
   * Podczas implementacji pobranie wytycznych **Modern Web Guidance** dla przełącznika motywu, kopiowania do schowka, responsywnych tabel i dostępności.
4. **Weryfikacja wizualna i jakościowa** w przeglądarce (`1440`, `1024`, `768`, `390`, `320` px, tryb ciemny i jasny, oba języki EN i PL, sprawdzanie kontrastu, brak przewijania poziomego, działanie przycisków i linków względnych).
5. **Lokalny `git commit`** (wyłącznie `docs/PLAN_WWW.md` / `www/` — bez dotykania reszty projektu).
