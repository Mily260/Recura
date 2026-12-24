# PLAN_PHASE6.md — Reset hasła, kalendarz/prognoza/iCal, historia cen

Plan wdrożenia punktów 1–3 z rekomendacji kolejności. Zakres uzgodniony z właścicielem projektu.

## 0. Stan wyjściowy (zweryfikowany w kodzie)

* REC-01…04 oraz większość REC-05…10 z `SECURITY_AUDIT_2026-12-22.md` zostały już naprawione i zmergowane w PR #2 (rate limiter, `ValidateOnStart` dla JWT, limity interwałów, atomowa rotacja refresh tokena, CSP, `queryClient.clear()`, status `Pending` w `NotificationLog`, TLS dla SMTP). **Nie planujemy ich ponownie** — dopisujemy tylko adnotację o statusie w raporcie audytu.
* Brakuje: resetu hasła, widoku kalendarza, prognozy i historii cen.
* `PaymentRecords` są niezmiennymi snapshotami i już mają endpoint `GET /payment-records?subscriptionId=` — historia cen nie wymaga nowej tabeli.
* Frontend nie ma biblioteki wykresów — używamy lekkich wykresów w SVG/CSS (zero nowych zależności).

## 1. Reset hasła (Faza 6.1)

**Decyzje:** reset działa tylko gdy skonfigurowano SMTP **i** `PUBLIC_BASE_URL` (nie ufamy nagłówkowi `Host`); `forgot-password` zawsze zwraca `202` (brak enumeracji kont); po resecie unieważniamy wszystkie refresh tokeny.

| Warstwa | Zmiana |
|---|---|
| Domain | `PasswordResetToken` (`Id`, `UserId`, `TokenHash` SHA-256, `ExpiresAt` = +1h, `UsedAt`, `CreatedAt`). |
| Infra | Migracja `AddPasswordResetTokens` (unikalny indeks `TokenHash`), `IEmailSender` wydzielony z `SmtpNotificationProvider` (jedna implementacja SMTP, TLS wymagany). |
| API | `POST /auth/forgot-password`, `POST /auth/reset-password` (oba `RequireRateLimiting("auth")`, limit body 64 KB); `AuthConfigResponse.PasswordResetEnabled`. Reset atomowy: `ExecuteUpdate … WHERE UsedAt IS NULL AND ExpiresAt > now` = 1 wiersz, inaczej 400. Nowe żądanie unieważnia poprzednie tokeny użytkownika. |
| Web | Ekrany `forgot` i `reset` w `AuthScreen` (link „Nie pamiętam hasła” tylko gdy `passwordResetEnabled`), trasa `?reset_token=`; teksty w `en.json` / `pl.json`. |
| Docs/config | `PUBLIC_BASE_URL` w `.env.example`, `docker-compose.yml`, README. |
| Testy | Endpointy: 202 dla nieznanego e-maila, reset jednorazowy, token wygasły, unieważnienie refresh tokenów, rate limit; frontend: przepływ forgot → reset. |

## 2. Kalendarz, prognoza, iCal (Faza 6.2)

**Decyzje:** jedna strona `/calendar` (siatka miesiąca + wykres prognozy 12 mies.); feed iCal pod prywatnym URL-em z losowym tokenem per użytkownik (hash w DB, rotacja/unieważnienie w Ustawieniach).

| Warstwa | Zmiana |
|---|---|
| Application | `CalendarCalculator.Compute(...)` — czysty serwis: pozycje z `BillingDateCalculator.GetOccurrencesInRange` (od dziś, zakotwiczone w `BillingAnchorDate`) + faktyczne `PaymentRecords` dla dat przeszłych; `Trial` = jedna pozycja na `TrialEndDate`; `Paused`/`Cancelled` pomijane. Kwoty w walucie bazowej przez istniejący `CurrencyConverter`. Prognoza = grupowanie tych samych pozycji po miesiącach (`decimal`, brakujące waluty raportowane jak w dashboardzie). |
| API | `GET /calendar?month=YYYY-MM`, `GET /forecast?months=12` (1–24); `GET/POST/DELETE /calendar/feed` (status / utwórz-rotuj, URL zwracany raz / unieważnij); anonimowy `GET /calendar/feed/{token}.ics` (rate limit, wiele nagłówków bezpieczeństwa jak reszta API). |
| Domain/Infra | `User.CalendarFeedTokenHash` (nullable, unikalny indeks) + migracja `AddCalendarFeedToken`. |
| iCal | Ręcznie generowany RFC 5545 (całodniowe `VEVENT`, stabilny `UID`, escaping, składanie linii 75 B) — bez nowej zależności. Zakres: 12 miesięcy w przód. |
| Web | Strona `/calendar` (nawigacja miesięczna, lista dnia, wykres słupkowy prognozy, tryb prywatności respektowany przez `MaskedMoney`); sekcja „Kalendarz iCal” w Ustawieniach (kopiuj URL, rotuj, wyłącz). |
| Testy | Jednostkowe `CalendarCalculatorTests` (31. dnia, 29 lutego, trial, pominięte statusy, brak kursu), `IcsFormatterTests` (escaping, folding), integracyjne endpointów i tokena feedu. |

## 3. Historia cen i wykrywanie podwyżek (Faza 6.3)

**Decyzje:** bez nowej tabeli — historia cen to kolejne `PaymentRecords` danej subskrypcji; zmiana `AmountOriginal` w tej samej walucie = podwyżka/obniżka. Bez powiadomień (tylko UI).

| Warstwa | Zmiana |
|---|---|
| Application | `PriceHistoryCalculator` (czysty): punkty zmiany ceny, ostatnia zmiana (`From`, `To`, `Percent`, `ChangedOn`), `LifetimeSpend` jako suma `AmountBase` rekordów w bieżącej walucie bazowej (`// shortcut:` przy zmianie waluty bazowej rekordy w starej walucie są pomijane). |
| API | `GET /subscriptions/{id}/price-history`, `GET /price-changes` (ostatnia zmiana per subskrypcja, tylko niezerowe). |
| Web | W modalu/szczegółach subskrypcji: wykres liniowy cen + Lifetime Spend; plakietka „podrożało o X%” na liście subskrypcji i w nadchodzących płatnościach na Dashboardzie. |
| Testy | Jednostkowe `PriceHistoryCalculatorTests` (stała cena, wzrost, spadek, zmiana waluty, pojedynczy rekord), integracyjne endpointów, test komponentu plakietki. |

## 4. Kolejność i kryteria ukończenia

1. 6.1 → 6.2 → 6.3, każda część w osobnym commicie, `make check` zielony po każdej.
2. Kontrakty OpenAPI (nowe endpointy mają `WithName/WithSummary/Produces`), wszystkie teksty UI w `en.json` i `pl.json`, kwoty wyłącznie `decimal`, daty rozliczeniowe `DateOnly`, znaczniki `DateTimeOffset` UTC.
3. Poza zakresem (świadomie): powiadomienia o podwyżkach, tabela `price_changes`, weryfikacja e-mail, 2FA, biblioteka wykresów.
