# SPEC.md — Specyfikacja Funkcjonalna (Recura)

## 1. Wizja projektu
**Recura** to open-source'owy, self-hosted tracker subskrypcji. Aplikacja pozwala kontrolować cykliczne wydatki, pilnować darmowych okresów próbnych (*trials*), przewidywać nadchodzące obciążenia konta i analizować koszty w różnych walutach.

* **Model wdrożenia:** Self-hosted (Docker Compose) dla użytkownika i znajomych, publiczne repozytorium na GitHubie (`recura`).
* **Platformy:** Web + PWA (Faza 1), natywna aplikacja Android korzystająca z tego samego REST API (Faza 2).

---

## 2. Zakres MVP (Wersja 1.0)

### 2.1. Konta użytkowników i konfiguracja
* Rejestracja i logowanie (e-mail + hasło hashowane Argon2id).
* Ustawienia profilu:
  * Waluta bazowa (np. `PLN`, `EUR`, `USD`).
  * Strefa czasowa użytkownika (IANA, np. `Europe/Warsaw`) — używana do wysyłki powiadomień o właściwej porze dnia.
  * Preferowana godzina otrzymywania powiadomień (domyślnie `09:00` czasu lokalnego).
  * Język interfejsu (`pl`, `en`).
* Możliwość zablokowania otwartej rejestracji przez zmienną środowiskową (`ALLOW_REGISTRATION=false`) dla prywatnych instancji.

### 2.2. Zarządzanie subskrypcjami (CRUD)
Każda subskrypcja zawiera:
* Nazwę, opis/notatkę, ikonę (z katalogu lub własną/domyślną), kategorię.
* Cenę (`decimal`) i walutę oryginalną (ISO 4217).
* Cykl rozliczeniowy: jednostka (`Day`, `Week`, `Month`, `Year`) + interwał (np. co `1` miesiąc, co `3` miesiące, co `14` dni).
* Datę zakotwiczenia (`BillingAnchorDate`) i wyliczoną kolejną datę płatności (`NextBillingDate`).
* Status: `Active`, `Trial`, `Paused`, `Cancelled`.
* Dla statusu `Trial`: datę zakończenia okresu próbnego (`TrialEndDate`).
* Przypisaną metodę płatności (opcjonalnie).
* Link do strony zarządzania/anulowania subskrypcji (`CancelUrl`).
* Indywidualne ustawienie przypomnienia: na $X$ dni przed płatnością (domyślnie np. 3 dni, dla trialu 1–2 dni).

### 2.3. Katalog szablonów popularnych usług
* Przechowywany jako pliki JSON w repozytorium (`/catalog/services/*.json`), ładowany przy starcie aplikacji.
* Pozwala wyszukać popularną usługę (np. Spotify, Netflix, Allegro Smart, Hetzner, YouTube Premium) i jednym kliknięciem wypełnić formularz (nazwa, ikona SVG, kategoria, link do anulowania, sugerowane plany).
* Przykładowy format pliku szablonu:

```json
{
  "slug": "spotify",
  "name": "Spotify",
  "aliases": ["Spotify Music"],
  "category": "streaming",
  "icon": "spotify.svg",
  "websiteUrl": "https://www.spotify.com",
  "cancelUrl": "https://www.spotify.com/account/subscription/",
  "defaultCurrency": "PLN",
  "plans": [
    { "name": "Individual", "price": 23.99, "intervalUnit": "Month", "intervalCount": 1 },
    { "name": "Duo", "price": 30.99, "intervalUnit": "Month", "intervalCount": 1 },
    { "name": "Family", "price": 37.99, "intervalUnit": "Month", "intervalCount": 1 }
  ]
}
```

### 2.4. Metody płatności (bez wrażliwych danych)
* Prosta lista etykiet (np. „Revolut wirtualna”, „mBank Visa”, „PayPal”).
* Opcjonalna data wygaśnięcia karty (`ExpiryMonth`, `ExpiryYear`) w celu generowania alertu na 30 dni przed wygaśnięciem karty, jeśli są do niej podpięte aktywne subskrypcje.
* **Brak** przechowywania numerów kart, CVV ani danych wrażliwych (brak wymogów PCI-DSS).

### 2.5. Dashboard i normalizacja kosztów
* **Podsumowanie finansowe (w walucie bazowej):**
  * Znormalizowany koszt miesięczny (np. subskrypcja roczna dzielona przez 12, tygodniowa mnożona przez $\frac{52}{12}$).
  * Znormalizowany koszt roczny.
  * Suma wydatków już poniesionych w bieżącym miesiącu kalendarzowym vs. pozostałych do zapłaty w tym miesiącu.
* **Najbliższe płatności:** lista obciążeń w horyzoncie 7 i 30 dni.
* **Podział na kategorie:** prosty wykres kołowy/paskowy pokazujący strukturę wydatków.
* **Tryb prywatności (Privacy Mode):** przełącznik w nagłówku rozmywający/ukrywający kwoty na ekranie.

### 2.6. Wielowalutowość
* Automatyczne pobieranie dziennych kursów walut raz na dobę (np. darmowe API Europejskiego Banku Centralnego / Frankfurter API lub NBP) i zapisywanie w lokalnej tabeli `ExchangeRates`.
* W przypadku chwilowej niedostępności API zewnętrznego aplikacja używa ostatniego zapisanego kursu (graceful degradation).

### 2.7. System powiadomień
* Alerty przed odnowieniem subskrypcji (na $X$ dni przed `NextBillingDate`).
* Priorytetowe alerty przed końcem okresu próbnego (`TrialEndDate`).
* Alerty o wygasającej karcie płatniczej (30 dni przed końcem ważności).
* Kanały w MVP:
  1. **Web Push (PWA)** — natywne powiadomienia w przeglądarce i na telefonie.
  2. **E-mail (SMTP)** — konfigurowane zmiennymi środowiskowymi przez administratora instancji.
  3. **Webhook** — generyczny JSON POST (łatwa integracja z Discordem, Telegramem, ntfy, Gotify, Home Assistant).

### 2.8. Eksport i import danych
* Pełny eksport danych użytkownika do formatu **JSON** (backup) oraz **CSV** (arkusze kalkulacyjne).
* Import z pliku JSON wygenerowanego przez Recura.

---

## 3. Funkcje rozwojowe (V2+ — poza zakresem MVP)
* **Natywna aplikacja Android** (Kotlin + Jetpack Compose) z obsługą trybu offline.
* **Dzielenie subskrypcji (Plany rodzinne):** podział kosztu na współdzielących i śledzenie rozliczeń („kto oddał”).
* **Widok kalendarza:** miesięczna siatka obciążeń.
* **Historia zmian cen i wykresy trendów:** wizualizacja podwyżek danej usługi w czasie oraz *Lifetime Spend*.
* **Logowanie OIDC / SSO:** wsparcie dla Authentik, Authelia, Pocket ID.
* **Automatyzacja wprowadzania:** parsowanie faktur z e-maila (IMAP) lub import wyciągów CSV z banku.