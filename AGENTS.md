# AGENTS.md — Wytyczne dla Agenta AI (Recura)

Ten plik zawiera bezwzględne zasady architektoniczne, domenowe i jakościowe dla repozytorium **Recura**. Przed rozpoczęciem każdego zadania zapoznaj się z odpowiednimi plikami w katalogu `docs/` (`SPEC.md`, `ARCHITECTURE.md`, `DATABASE.md`, `ROADMAP.md`).

---

## 1. Stack technologiczny

* **Backend:** C# / ASP.NET Core (.NET 10 LTS), Modularny Monolit (`Recura.*`), Minimal APIs lub Kontrolery REST (`/api/v1/...`), OpenAPI 3.1.
* **Baza danych:** PostgreSQL + Entity Framework Core (Npgsql) z migracjami Code-First.
* **Zadania w tle:** Wbudowane `BackgroundService` / `IHostedService` (bez zewnętrznych brokerów typu Redis w MVP).
* **Frontend:** React + TypeScript + Vite + Tailwind CSS + `vite-plugin-pwa` + `i18next`.
* **Klient API na frontendzie:** Generowany automatycznie ze specyfikacji OpenAPI backendu (`openapi-typescript`).
* **Infrastruktura:** Docker + Docker Compose (jeden kontener aplikacji serwujący API i zbudowane SPA + kontener PostgreSQL).

---

## 2. Bezwzględne zasady domenowe (KRYTYCZNE)

1. **Finanse i waluty — ZAKAZ `float` i `double`:**
   * W C# do kwot i kursów walut używaj **wyłącznie** typu `decimal`.
   * W bazie danych używaj `NUMERIC(12, 2)` dla kwot oraz `NUMERIC(12, 6)` dla kursów walut.
   * Na frontendzie nie wykonuj krytycznych obliczeń finansowych — polegaj na wartościach z API lub formatuj przez `Intl.NumberFormat`.
2. **Arytmetyka dat (Pułapka 31. dnia miesiąca):**
   * **NIGDY** nie obliczaj kolejnej daty płatności przez proste dodanie miesiąca do `NextBillingDate`.
   * Zawsze wyliczaj daty względem `BillingAnchorDate` (dnia zakotwiczenia), przycinając dzień do ostatniego dnia krótszego miesiąca (np. 31 sty -> 28/29 lut -> 31 mar).
   * Wszystkie daty rozliczeniowe (bez godziny) zapisuj jako `DateOnly`. Znaczniki czasu (audit, logi, powiadomienia) zapisuj jako `DateTimeOffset` w strefie **UTC**.
3. **Niezmienność historii płatności:**
   * Zmiana ceny w encji `Subscription` **nie może** modyfikować historycznych rekordów w `PaymentRecords`. Każdy rekord płatności jest niezmienną migawką (snapshotem) z kwotą i kursem z dnia obciążenia.
4. **Idempotentność powiadomień:**
   * Przed wysłaniem jakiegokolwiek przypomnienia worker musi sprawdzić tabelę `NotificationLogs` pod kątem pary `(SubscriptionId, TargetBillingDate, Channel)`. Duplikaty są niedopuszczalne.
5. **Gotowość pod aplikację Android (API-First):**
   * Każda zmiana w kontraktach API musi być odzwierciedlona w schemacie OpenAPI.
   * Główne encje domenowe muszą posiadać pola `UpdatedAt` (UTC) oraz `DeletedAt` (Soft Delete) na potrzeby przyszłej synchronizacji mobilnej.
6. **Internacjonalizacja (i18n):**
   * Na frontendzie **nie wpisuj** tekstów UI na sztywno w komponentach. Każdy tekst musi trafiać do plików tłumaczeń (`en.json` oraz `pl.json`).
7. **Bezpieczeństwo wychodzących Webhooków:**
   * `https://` jest dozwolone wszędzie z wyjątkiem adresów link-local / metadanych chmury (`169.254.0.0/16`, `fe80::/10`, `fd00:ec2::254`).
   * Zwykłe `http://` jest domyślnie zablokowane i dozwolone **wyłącznie** dla prywatnych sieci LAN/Docker/loopback przy `ALLOW_LAN_HTTP_WEBHOOKS=true` (z `AllowAutoRedirect = false`).
8. **Zasoby marki:**
   * Nie nadpisuj gotowych zasobów marki w `src/Recura.Web/public/` (`favicon*`, `pwa*`, `apple-touch-icon.png`, `site.webmanifest`) ani `src/Recura.Web/src/styles/theme.css`.

---

## 3. Konwencje kodu i struktura

* **Język kodu:** Cały kod, nazwy klas, metod, tabel, endpointów API oraz komentarze w kodzie pisz po **angielsku**.
* **C# / .NET:**
  * Włączone `<Nullable>enable</Nullable>` oraz `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`.
  * Używaj `record` dla DTO (Request/Response).
  * Walidacja danych wejściowych przez `FluentValidation`.
  * Logika biznesowa (szczególnie silnik dat i walut) musi być odizolowana od warstwy HTTP i EF Core (czyste serwisy domenowe, łatwe do testowania jednostkowego).
* **TypeScript / React:**
  * Ścisły tryb TypeScript (`"strict": true`), zakaz używania typu `any`.
  * Komponenty funkcyjne, wydzielone custom hooki do komunikacji z API (TanStack Query).

---

## 4. Pętla weryfikacji (Quality Gate)

Przed oznaczeniem jakiegokolwiek zadania jako ukończone, **MUSISZ** uruchomić poniższe komendy (lub zbiorcze `make check`) i upewnić się, że wszystkie przechodzą bez błędów i ostrzeżeń:

```bash
# Backend
dotnet format --verify-no-changes
dotnet build --no-incremental
dotnet test

# Frontend
cd src/Recura.Web
npm run lint
npm run format:check
npm run typecheck
npm run test
npm run build
```

## 5. Zasady pracy z repozytorium

* Pracuj małymi krokami (Vertical Slices) zgodnie z `docs/ROADMAP.md`.
* Dla każdej nowej reguły w silniku rozliczeń (daty, waluty, normalizacja kosztów) pisz testy jednostkowe (xUnit) **przed** lub równolegle z implementacją (TDD).
* Nie dodawaj zewnętrznych płatnych usług chmurowych ani zależności łamiących self-hosting w Dockerze.
* Po wygenerowaniu migracji EF Core (`dotnet-ef`) uruchom `dotnet format Recura.sln` oraz wyciągnij stałe tablice kolumn indeksów złożonych do pól `private static readonly string[]` (wymóg `CA1861` przy `TreatWarningsAsErrors`), a zgodność modelu weryfikuj przez `MigrationTests`.