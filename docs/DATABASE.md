# DATABASE.md — Model Danych (Recura / PostgreSQL + EF Core)

Wszystkie identyfikatory główne to `UUID` (`Guid` w C#, generowane jako UUIDv7 dla lepszej wydajności indeksów). Wszystkie znaczniki czasu (`*_at`) to `TIMESTAMPTZ` (UTC). Daty kalendarzowe bez godziny to `DATE` (`DateOnly` w C#).

---

## 1. Diagram relacji (ERD)

```mermaid
erDiagram
    USERS ||--o{ REFRESH_TOKENS : has
    USERS ||--o{ CATEGORIES : owns
    USERS ||--o{ PAYMENT_METHODS : owns
    USERS ||--o{ SUBSCRIPTIONS : owns
    USERS ||--o{ NOTIFICATION_CHANNELS : configures
    CATEGORIES ||--o{ SUBSCRIPTIONS : categorizes
    PAYMENT_METHODS ||--o{ SUBSCRIPTIONS : pays_for
    SUBSCRIPTIONS ||--o{ PAYMENT_RECORDS : generates
    SUBSCRIPTIONS ||--o{ NOTIFICATION_LOGS : triggers
```

---

## 2. Szczegółowy opis tabel

### `users`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator użytkownika |
| `email` | `VARCHAR(255)` | UNIQUE, NOT NULL | Adres e-mail (login) |
| `password_hash` | `TEXT` | NOT NULL | Hash Argon2id |
| `base_currency` | `CHAR(3)` | NOT NULL, DEFAULT `'PLN'` | Waluta bazowa (ISO 4217) |
| `timezone` | `VARCHAR(64)` | NOT NULL, DEFAULT `'UTC'` | Strefa IANA (np. `Europe/Warsaw`) |
| `locale` | `VARCHAR(10)` | NOT NULL, DEFAULT `'en'` | Język UI (`pl`, `en`) |
| `notify_time_local` | `TIME` | NOT NULL, DEFAULT `'09:00'` | Preferowana godzina alertów |
| `created_at` | `TIMESTAMPTZ` | NOT NULL | Data utworzenia |
| `updated_at` | `TIMESTAMPTZ` | NOT NULL | Data ostatniej modyfikacji |

### `refresh_tokens`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator |
| `user_id` | `UUID` | FK -> `users.id` (CASCADE) | Właściciel tokenu |
| `token_hash` | `VARCHAR(255)` | UNIQUE, NOT NULL | Hash SHA-256 tokenu |
| `device_name` | `VARCHAR(100)` | NULL | Nazwa urządzenia (np. „Chrome”, „Pixel 9”) |
| `expires_at` | `TIMESTAMPTZ` | NOT NULL | Data wygaśnięcia |
| `revoked_at` | `TIMESTAMPTZ` | NULL | Data unieważnienia |
| `created_at` | `TIMESTAMPTZ` | NOT NULL | Data utworzenia |

### `categories`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator |
| `user_id` | `UUID` | FK -> `users.id` (CASCADE) | Właściciel |
| `name` | `VARCHAR(100)` | NOT NULL | Nazwa kategorii |
| `color_hex` | `CHAR(7)` | NOT NULL | Kolor na wykresach (np. `#3B82F6`) |
| `icon` | `VARCHAR(50)` | NULL | Nazwa ikony |
| `updated_at` | `TIMESTAMPTZ` | NOT NULL | Do synchronizacji |
| `deleted_at` | `TIMESTAMPTZ` | NULL | Soft delete |

### `payment_methods`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator |
| `user_id` | `UUID` | FK -> `users.id` (CASCADE) | Właściciel |
| `name` | `VARCHAR(100)` | NOT NULL | Etykieta (np. „Revolut Wirtualna”) |
| `type` | `VARCHAR(30)` | NOT NULL | `Card`, `BankAccount`, `PayPal`, `Other` |
| `expiry_month` | `SMALLINT` | NULL | Miesiąc wygaśnięcia (1–12) |
| `expiry_year` | `SMALLINT` | NULL | Rok wygaśnięcia (np. 2028) |
| `updated_at` | `TIMESTAMPTZ` | NOT NULL | Do synchronizacji |
| `deleted_at` | `TIMESTAMPTZ` | NULL | Soft delete |

### `subscriptions`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator |
| `user_id` | `UUID` | FK -> `users.id` (CASCADE) | Właściciel |
| `category_id` | `UUID` | FK -> `categories.id` (SET NULL) | Kategoria |
| `payment_method_id` | `UUID` | FK -> `payment_methods.id` (SET NULL) | Metoda płatności |
| `catalog_slug` | `VARCHAR(100)` | NULL | Powiązanie z szablonem (opcjonalne) |
| `name` | `VARCHAR(150)` | NOT NULL | Nazwa subskrypcji |
| `notes` | `TEXT` | NULL | Notatki użytkownika |
| `icon` | `VARCHAR(255)` | NULL | Ścieżka/nazwa ikony |
| `status` | `VARCHAR(20)` | NOT NULL | `Active`, `Trial`, `Paused`, `Cancelled` |
| `amount` | `NUMERIC(12, 2)` | NOT NULL | Aktualna cena w oryginalnej walucie |
| `currency` | `CHAR(3)` | NOT NULL | Waluta oryginalna (ISO 4217) |
| `interval_unit` | `VARCHAR(10)` | NOT NULL | `Day`, `Week`, `Month`, `Year` |
| `interval_count` | `INT` | NOT NULL, CHECK > 0 | Co ile jednostek (np. 1, 3, 14) |
| `billing_anchor_date` | `DATE` | NOT NULL | Data zakotwiczenia cyklu |
| `next_billing_date` | `DATE` | NOT NULL | Wyliczona kolejna data obciążenia |
| `trial_end_date` | `DATE` | NULL | Koniec okresu próbnego |
| `notify_days_before` | `INT` | NOT NULL, DEFAULT `3` | Ile dni przed wysłać alert |
| `cancel_url` | `VARCHAR(500)` | NULL | Link do anulowania |
| `created_at` | `TIMESTAMPTZ` | NOT NULL | Data dodania |
| `updated_at` | `TIMESTAMPTZ` | NOT NULL | Do synchronizacji |
| `deleted_at` | `TIMESTAMPTZ` | NULL | Soft delete |

### `payment_records` (Niezmienna księga historii)
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `id` | `UUID` | PK | Identyfikator |
| `subscription_id` | `UUID` | FK -> `subscriptions.id` (CASCADE) | Subskrypcja |
| `user_id` | `UUID` | FK -> `users.id` (CASCADE) | Właściciel (denormalizacja dla szybkich zapytań) |
| `billing_date` | `DATE` | NOT NULL | Data cyklu, którego dotyczy płatność |
| `amount_original` | `NUMERIC(12, 2)` | NOT NULL | Kwota w walucie oryginalnej |
| `currency_original` | `CHAR(3)` | NOT NULL | Waluta oryginalna |
| `exchange_rate_used` | `NUMERIC(12, 6)` | NOT NULL | Zastosowany kurs przeliczeniowy |
| `amount_base` | `NUMERIC(12, 2)` | NOT NULL | Kwota przeliczona na walutę bazową |
| `currency_base` | `CHAR(3)` | NOT NULL | Waluta bazowa w momencie płatności |
| `created_at` | `TIMESTAMPTZ` | NOT NULL | Data zaksięgowania |

### `exchange_rates`
| Kolumna | Typ (PostgreSQL) | Ograniczenia | Opis |
| :--- | :--- | :--- | :--- |
| `base_currency` | `CHAR(3)` | PK (część) | Waluta bazowa kursu (np. `EUR`) |
| `target_currency` | `CHAR(3)` | PK (część) | Waluta docelowa (np. `PLN`) |
| `rate_date` | `DATE` | PK (część) | Dzień notowania |
| `rate` | `NUMERIC(12, 6)` | NOT NULL | Kurs przeliczeniowy |
| `fetched_at` | `TIMESTAMPTZ` | NOT NULL | Czas pobrania z API |

### `notification_channels` & `notification_logs`
* `notification_channels`: przechowuje skonfigurowane kanały użytkownika (`id`, `user_id`, `type`: `Email`/`WebPush`/`Webhook`, `is_enabled`, `config_json` w formacie `JSONB` — np. endpoint WebPush lub URL webhooka).
* `notification_logs`: rejestr wysłanych powiadomień (`id`, `user_id`, `subscription_id`, `channel_type`, `target_date`, `notification_kind`: `Renewal`/`TrialEnding`/`CardExpiring`, `sent_at`, `status`, `error_message`).
  * **Indeks unikalny (Idempotentność):** `UNIQUE (subscription_id, target_date, notification_kind, channel_type)` (dla `status = 'Sent'`).