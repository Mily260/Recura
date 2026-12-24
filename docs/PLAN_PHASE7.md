# PLAN_PHASE7.md — Okresy promocyjne, presety powiadomień, tokeny API (PAT) i OIDC/SSO

Plan wdrożenia punktów 4–6 z rekomendacji kolejności. Zakres uzgodniony z właścicielem projektu.

## 0. Stan wyjściowy (zweryfikowany w kodzie)

* Katalog `/catalog/services` zawiera już **86** szablonów usług (w tym polskie), więc w tym etapie nie rozbudowujemy katalogu.
* `Subscription` ma dziś jedno stałe pole `Amount` (`NUMERIC(12,2)`).
* `WebhookNotificationProvider` obsługuje wyłącznie generyczny JSON POST; brak presetów dla ntfy/Discord/Gotify/Telegram/Home Assistant.
* Autoryzacja opiera się wyłącznie na JWT + Refresh Token; brak tokenów PAT, brak roli administratora i brak OIDC/SSO.

---

## 1. Okresy promocyjne (Faza 7.1)

**Decyzja:** dwa opcjonalne pola na `Subscription`: `PromoAmount` (`decimal?`, ta sama waluta co `Amount`) i `PromoEndsOn` (`DateOnly?`, włącznie). Jedna funkcja domenowa `Subscription.GetEffectiveAmount(DateOnly onDate)` używana we wszystkich obliczeniach.

| Warstwa | Zmiana |
|---|---|
| Domain | `PromoAmount` (`decimal?`), `PromoEndsOn` (`DateOnly?`) + `GetEffectiveAmount(DateOnly onDate)` (zwraca `PromoAmount.Value`, gdy oba pola są ustawione i `onDate <= PromoEndsOn`, w przeciwnym razie `Amount`). |
| Infra | Migracja `AddSubscriptionPromoPricing` (`promo_amount NUMERIC(12,2)`, `promo_ends_on date`). |
| Application | Walidacja (oba pola razem lub oba puste, `PromoAmount >= 0`, `PromoEndsOn` w dozwolonym zakresie dat), pola w `SubscriptionRequest`/`SubscriptionResponse`, obsługa w `DashboardCalculator`, `CalendarCalculator`, `BillingCycleProcessor`, `NotificationProcessor` oraz eksporcie/imporcie JSON + CSV. |
| Web | Pola promocyjne (cena promocyjna + data końca) w `SubscriptionModal`, wyraźne oznaczenie aktywnej promocji (np. „Cena promocyjna do …”, przekreślona cena regularna) w `SubscriptionsPage`, tłumaczenia EN/PL. |
| Testy | Jednostkowe dla `GetEffectiveAmount`, `DashboardCalculator`, `CalendarCalculator`, `BillingCycleProcessor` (obciążenie przed i po `PromoEndsOn`), CRUD + import/export, testy frontendowe. |

---

## 2. Presety powiadomień (Faza 7.2)

**Decyzja:** pole `Preset` (`Generic`, `Discord`, `Ntfy`, `Gotify`, `Telegram`, `HomeAssistant`) w `WebhookChannelConfig` — zero nowych typów kanałów w DB. Istniejący `WebhookNotificationProvider` buduje żądanie zgodnie z presetem, z zachowaniem walidacji SSRF/DNS-pinningu.

| Warstwa | Zmiana |
|---|---|
| Application | Enum `WebhookPreset` + rozszerzenie `WebhookChannelConfig(string Url, WebhookPreset Preset = WebhookPreset.Generic, string? ChatId = null, string? Token = null)` (wszystkie istniejące JSON-y z samym `url` nadal działają jako `Generic`). Walidacja dodatkowych pól (np. `ChatId` dla `Telegram`, bez sekretów w zwykłym logu; redakcja `Token` w odpowiedziach API). |
| Infra | `WebhookPayloadFormatter` — czyste mapowanie `(WebhookChannelConfig, NotificationPayload)` na `HttpRequestMessage`: `Generic`/`HomeAssistant` (JSON), `Discord` (`{ content }`), `Ntfy` (plain text + nagłówki `Title`, `Tags`, `Authorization: Bearer` gdy podano token), `Gotify` (`{ title, message, priority }` + `X-Gotify-Key`), `Telegram` (`{ chat_id, text }`). |
| Web | Selektor presetu w formularzu kanału Webhook w `ManageNotifications`, podpowiedzi URL i warunkowe pola (`Chat ID` dla Telegrama, opcjonalny token dla ntfy/Gotify), EN/PL. |
| Testy | Jednostkowe `WebhookPayloadFormatterTests` dla wszystkich 6 presetów, walidacja + redakcja sekretu w `NotificationEndpointsTests`, test UI w `ManageNotifications.test.tsx`. |

---

## 3. Tokeny API — Personal Access Tokens (Faza 7.3)

**Decyzja:** tokeny `rec_<losowe>` z zakresem `ReadOnly` (domyślny — dozwolone tylko `GET`/`HEAD`/`OPTIONS`) lub `ReadWrite`; hash SHA-256 w tabeli `api_tokens`; autoryzacja nagłówkiem `Authorization: Bearer rec_...`. Zarządzanie tokenami wyłącznie dla sesji JWT (nie przez inny PAT).

| Warstwa | Zmiana |
|---|---|
| Domain | `ApiToken` (`Id`, `UserId`, `Name`, `TokenPrefix`, `TokenHash`, `Scope` = `ReadOnly`/`ReadWrite`, `ExpiresAt?`, `LastUsedAt?`, `RevokedAt?`, `CreatedAt`). |
| Infra | Migracja `AddApiTokens` (unikalny indeks `token_hash`, indeks `user_id`); `ApiTokenAuthenticationHandler` podpięty przez politykę schematu `BearerOrPat` (token zaczynający się od `rec_` → weryfikacja hash w DB, aktualizacja `LastUsedAt`, odrzucenie metod zapisu dla `ReadOnly` z `403`). |
| API | `GET /api/v1/auth/tokens`, `POST /api/v1/auth/tokens` (zwraca jawny token tylko raz), `DELETE /api/v1/auth/tokens/{id}` — wymagają sesji JWT (`RequireAuthorization("JwtOnly")`). |
| Web | Sekcja „Tokeny API” w Ustawieniach (lista tokenów z prefiksem, zakresem, ostatnim użyciem, datą wygaśnięcia; tworzenie z jednorazowym skopiowaniem; unieważnianie), EN/PL. |
| Testy | Integracyjne: dostęp `ReadOnly` (GET 200, POST 403), `ReadWrite` (POST 201), wygasły/unieważniony (401), brak zarządzania PAT-ami przez PAT (403); testy frontendowe. |

---

## 4. OIDC / SSO z panelem administratora (Faza 7.4)

**Decyzja:** obsługa wielu providerów OIDC w bazie danych (Authentik, Authelia, Pocket ID itd.) konfigurowanych przez administratora. Pierwszy zarejestrowany użytkownik dostaje `IsAdmin = true` (plus opcjonalny `ADMIN_EMAIL` z env). `ClientSecret` szyfrowany AES-256-GCM kluczem pochodnym z `ENCRYPTION_KEY` (lub `JWT_SECRET` przez HKDF, gdy brak `ENCRYPTION_KEY`). Konta mapowane przez `user_external_logins (ProviderId, Subject)` + automatyczne linkowanie po zweryfikowanym e-mailu (`email_verified = true`).

| Warstwa | Zmiana |
|---|---|
| Domain | `User.IsAdmin` (`bool`), `User.PasswordHash` (`string?`, nullable dla kont OIDC-only); encje `OidcProvider` (`Id`, `Slug`, `DisplayName`, `Issuer`, `ClientId`, `ClientSecretEncrypted?`, `Scopes`, `IsEnabled`, `AutoRegister`, `CreatedAt`, `UpdatedAt`) oraz `UserExternalLogin` (`Id`, `UserId`, `ProviderId`, `Subject`, `Email`, `CreatedAt`). |
| Infra | Migracja `AddOidcAndAdmin`; `SecretProtector` (AES-256-GCM + HKDF-SHA256); `OidcFlowService` (discovery `.well-known/openid-configuration` z walidacją URL, PKCE S256 + `state` + `nonce`, wymiana kodu na tokeny, weryfikacja podpisu `id_token` przez JWKS z `Microsoft.IdentityModel.Protocols.OpenIdConnect` — już obecne lub lekkie wywołanie discovery + `JsonWebTokenHandler`); jednorazowe kody wymiany w `IMemoryCache` (60s TTL) do przekazania tokenów SPA bez ujawniania JWT w URL. |
| API | Publiczne: `GET /api/v1/auth/oidc/providers` (lista włączonych providerów — `id`, `slug`, `displayName`), `GET /api/v1/auth/oidc/{slug}/login` (redirect do IdP), `GET /api/v1/auth/oidc/{slug}/callback` (redirect do `/?oidc_code=...`), `POST /api/v1/auth/oidc/exchange` (wymiana kodu na `AuthResponse` JWT+Refresh). Admin (`RequireAuthorization("AdminOnly")`): `GET/POST/PUT/DELETE /api/v1/admin/oidc/providers` (z redakcją sekretu `hasClientSecret`). `UserProfileResponse.IsAdmin`. |
| Web | Przyciski „Zaloguj przez {Provider}” w `AuthScreen` + obsługa `?oidc_code=` przy starcie; nowa zakładka „SSO / OIDC” w `SettingsPage` widoczna tylko dla `user.isAdmin` (CRUD providerów + gotowy callback URL do wklejenia w Authentik/Authelia/Pocket ID). |
| Docs/config | `ADMIN_EMAIL`, `ENCRYPTION_KEY` w `.env.example`, `docker-compose.yml`, `README.md`. |
| Testy | Jednostkowe `SecretProtectorTests`, integracyjne `AdminOidcEndpointsTests` (uprawnienia admina, CRUD, redakcja sekretu, promocja 1. użytkownika), `OidcLoginFlowTests` (stubowany serwer discovery/token/JWKS: nowy użytkownik, linkowanie po `email_verified=true`, odrzucenie niezweryfikowanego e-maila przy konflikcie, ponowne logowanie po `sub`, brak logowania hasłem dla konta OIDC-only), testy UI. |

---

## 5. Kolejność i kryteria ukończenia

1. 7.1 → 7.2 → 7.3 → 7.4, każda faza w osobnym commicie, `make check` zielony przed otwarciem PR.
2. Zgodność z `AGENTS.md`: kwoty `decimal` / `NUMERIC(12,2)`, daty rozliczeniowe `DateOnly`, znaczniki `DateTimeOffset` UTC, walidacja `FluentValidation`, OpenAPI metadata, pełne i18n EN/PL, brak regresji w `MigrationTests` i `ArchitectureTests`.
