# Recura — Specyfikacja Identyfikacji Wizualnej (Warm Ledger)

Niniejszy dokument stanowi źródło prawdy dla identyfikacji wizualnej aplikacji **Recura** (Open-Source Subscription Tracker) w wersjach Web, PWA oraz Android. W grudniu 2026 r. identyfikację przebudowano z generycznego dark-navy/cyan na autorski styl **Warm Ledger** (ciepły papier i tusz w trybie jasnym, ciepły węgiel i kość słoniowa w trybie ciemnym, jeden stonowany akcent szmaragdowy wyprowadzony z zielonego końca monogramu „R”).

---

## 1. Paleta kolorów

| Rola | Token CSS (`index.css`) | Light (domyślny) | Dark | Zastosowanie |
| :--- | :--- | :--- | :--- | :--- |
| **Paper / Charcoal** | `--ui-bg` | `#FAF8F4` | `#161513` | Główne tło aplikacji |
| **Parchment / Low** | `--ui-sidebar` / `--ui-surface-low` | `#F5F2EC` | `#1C1A18` | Nawigacja boczna, tła pomocnicze, paski postępu |
| **Surface** | `--ui-surface` | `#FFFFFF` | `#1E1C1A` | Kontrolki, dolny pasek mobilny, pola formularzy |
| **Raised** | `--ui-raised` | `#EFECE4` | `#24211E` | Stany hover, segmenty |
| **Active** | `--ui-active` | `#E7E2D8` | `#2E2A26` | Wyróżnione stany aktywne |
| **Hairline Border** | `--ui-border` | `#DDD7CB` | `#2F2B27` | Cienkie linie podziału księgi (1 px) |
| **Strong Border** | `--ui-border-strong` | `#C8C0B1` | `#443E38` | Obramowania pól i przycisków secondary |
| **Ink / Ivory** | `--ui-text` | `#1E1D1B` | `#EFE9DE` | Tekst główny oraz **wszystkie kwoty wydatków** |
| **Secondary Text** | `--ui-text-secondary` | `#59554E` | `#B5ADA0` | Etykiety, nawigacja nieaktywna, opisy |
| **Muted Text** | `--ui-text-muted` | `#6D675F` | `#948C80` | Metadane, podpowiedzi |
| **Emerald Accent** | `--ui-accent` | `#047857` | `#4CC38A` | Sygnet, główna akcja (CTA), aktywna zakładka, pasek postępu |
| **Emerald Soft** | `--ui-accent-soft` | `#E6F2ED` | `#163829` | Tło aktywnej pozycji nawigacji i komunikatów sukcesu |
| **Warning** | `--ui-warning` | `#9A5B00` | `#E5A93C` | Alert „Dziś”, brakujące kursy walut, niezapisane zmiany |
| **Danger** | `--ui-danger` | `#B42318` | `#F07167` | Błędy walidacji i akcje destrukcyjne |

---

## 2. Geometria sygnetu

- **Konstrukcja:** Monogram „R” wykreślony jedną ciągłą ścieżką wektorową ($G^1$), zachowany bez zmian kształtu.
- **Kolorystyka w Warm Ledger:** płaski, jednokolorowy szmaragd (`#047857` w trybie jasnym, `#4CC38A` w trybie ciemnym) — bez gradientów, cieni ani poświaty.
- **Ikona aplikacji / PWA:** pełny squircle w kolorze ciepłego węgla (`#161513`) z subtelną obwódką kości słoniowej i miękkim szmaragdem (`#4CC38A`).
- **Strefa ochronna (Clear Space):** minimum `0.25 × H` wokół znaku.

---

## 3. Typografia (100% self-hosted)

Wszystkie fonty są dołączone lokalnie przez `@fontsource-variable/*` i wspierają polskie znaki (`latin-ext`: `ą ć ę ł ń ó ś ź ż`):

- **Nagłówki stron i główna kwota miesięczna:** `Newsreader Variable` (`--font-display`, waga `500`).
- **Cały interfejs, przyciski, tabele i kwoty w listach:** `DM Sans Variable` (`--font-sans`, `tabular-nums` na wszystkich kwotach, datach i procentach).
- **Pola techniczne (URL webhooka, link anulowania, szczegóły błędów):** `JetBrains Mono Variable` (`--font-mono`).

---

## 4. Zasady anty-szablonowe (Warm Ledger)

- Hierarchia wynika z przestrzeni, cienkich linii podziału (`1 px hairline`) i skali typograficznej — nie z zagnieżdżonych kart.
- **Kwoty wydatków zawsze pozostają neutralne** (`--ui-text` / `--ui-text-secondary`), nigdy zielone.
- Brak `backdrop-filter`, pływających docków-pigułek, gradientów tła, efektów glow i emoji w interfejsie.
- Na ekranach dotykowych (`pointer: coarse`) wszystkie interaktywne kontrolki mają minimalny rozmiar celu `44 × 44 px`.
- Tryb kolorystyczny używa natywnego `<meta name="color-scheme" content="light dark">`, `light-dark()` i przełącznika 3-stanowego (`System / Jasny / Ciemny`).
