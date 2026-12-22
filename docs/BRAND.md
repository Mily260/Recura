# Recura — Specyfikacja Identyfikacji Wizualnej (Brand Guidelines)

Niniejszy dokument stanowi źródło prawdy dla identyfikacji wizualnej aplikacji **Recura** (Open-Source Subscription Tracker) w wersjach Web, PWA, GitHub oraz Android.

---

## 1. Paleta kolorów

| Nazwa | Token CSS | HEX | RGB | Zastosowanie |
| :--- | :--- | :--- | :--- | :--- |
| **Deep Navy** | `--color-recura-navy` | `#090D16` | `9, 13, 22` | Główne tło Dark Mode, tekst podstawowy w Light Mode |
| **Slate Surface** | `--color-recura-surface` | `#131B2E` | `19, 27, 46` | Karty UI, panele, tło bazowe ikon |
| **Elevated Surface** | `--color-recura-surface-elevated` | `#19233B` | `25, 35, 59` | Górny przystanek gradientu ikony aplikacji, stany hover |
| **Electric Cyan** | `--color-recura-cyan` | `#00D2FF` | `0, 210, 255` | Początek głównego gradientu (0%), focus, akcenty |
| **Emerald Mint** | `--color-recura-mint` | `#00F5A0` | `0, 245, 160` | Koniec głównego gradientu (100%), status *active*, oszczędności |
| **Ocean Cyan (Light)** | `--color-recura-cyan-light` | `#0284C7` | `2, 132, 199` | Wariant gradientu na jasnym tle (wyższy kontrast WCAG) |
| **Emerald Deep (Light)** | `--color-recura-mint-light` | `#059669` | `5, 150, 105` | Wariant gradientu na jasnym tle (wyższy kontrast WCAG) |
| **Crisp White** | `--color-recura-white` | `#F8FAFC` | `248, 250, 252` | Logotyp i tekst główny na ciemnym tle, tło w Light Mode |
| **Cool Slate** | `--color-recura-slate` | `#64748B` | `100, 116, 139` | Podpisy, etykiety pomocnicze w Light Mode |
| **Muted Slate** | `--color-recura-slate-muted` | `#94A3B8` | `148, 163, 184` | Podpisy, etykiety pomocnicze w Dark Mode |

### Gradienty systemowe
- **Brand Gradient (Dark Mode):** `linear-gradient(135deg, #00D2FF 0%, #00F5A0 100%)`
- **Brand Gradient (Light Mode):** `linear-gradient(135deg, #0284C7 0%, #059669 100%)`
- **App Icon Surface Gradient:** `linear-gradient(135deg, #19233B 0%, #090D16 100%)`

---

## 2. Geometria sygnetu i zasady użycia

- **Konstrukcja:** Monogram „R” wykreślony jedną ciągłą ścieżką wektorową z matematyczną ciągłością styczności ($G^1$).
- **Siatka bazowa:** `512 × 512 px`, stała szerokość obrysu `34 px`, jednolity kanał wewnętrzny `30 px` (odstęp osi `64 px`).
- **Strefa ochronna (Clear Space):** Minimum `0.25 × H` (gdzie `H` to wysokość sygnetu) wokół całego znaku.
- **Minimalne rozmiary:**
  - Sygnet samodzielny: `16 × 16 px` (favicon, przy mniejszych rozmiarach dopuszczalna korekta optyczna grubości kreski).
  - Logo poziome bez podpisu (`compact`): wysokość min. `24 px`.
  - Logo poziome z podpisem (`SUBSCRIPTION TRACKER`): wysokość min. `40 px`.
- **Niedozwolone modyfikacje:** nie rozciągaj nieproporcjonalnie, nie obracaj, nie zmieniaj kolejności kolorów w gradiencie, nie umieszczaj jasnego gradientu `#00D2FF → #00F5A0` bezpośrednio na białym tle (używaj wariantu `light`).

---

## 3. Typografia

- **Nagłówki i logotyp:** `Plus Jakarta Sans` (Bold 700, tracking `-0.02em`) — w plikach SVG logotyp jest zamieniony na krzywe, więc nie wymaga doinstalowanych fontów.
- **Interfejs użytkownika (UI):** `Inter` (Regular 400 / Medium 500 / SemiBold 600).
- **Kwoty i daty:** `font-variant-numeric: tabular-nums;` lub font monospace (`JetBrains Mono`) w widokach technicznych.

---

## 4. Struktura plików w paczce

```text
.
├── docs/
│   ├── BRAND.md                                     # Niniejsza specyfikacja marki
│   └── assets/
│       └── og-social-preview.png                    # Baner Social Preview na GitHub (1280×640)
├── branding/
│   ├── svg/
│   │   ├── recura-mark.svg                          # Sygnet główny (gradient, Dark Mode)
│   │   ├── recura-mark-light.svg                    # Sygnet główny (gradient wysokiego kontrastu, Light Mode)
│   │   ├── recura-mark-mono-white.svg               # Sygnet monochromatyczny biały
│   │   ├── recura-mark-mono-dark.svg                # Sygnet monochromatyczny ciemny
│   │   ├── recura-app-icon.svg                      # Ikona aplikacji (squircle 512×512)
│   │   ├── recura-logo-horizontal-dark.svg          # Logo poziome z podpisem (ciemne tło, krzywe)
│   │   ├── recura-logo-horizontal-light.svg         # Logo poziome z podpisem (jasne tło, krzywe)
│   │   ├── recura-logo-horizontal-mono-white.svg    # Logo poziome monochromatyczne białe
│   │   ├── recura-logo-horizontal-mono-dark.svg     # Logo poziome monochromatyczne ciemne
│   │   ├── recura-logo-compact-dark.svg             # Logo poziome bez podpisu (ciemne tło, do nawigacji)
│   │   ├── recura-logo-compact-light.svg            # Logo poziome bez podpisu (jasne tło, do nawigacji)
│   │   ├── recura-logo-stacked-dark.svg             # Logo pionowe (ciemne tło)
│   │   └── recura-logo-stacked-light.svg            # Logo pionowe (jasne tło)
│   └── png/
│       ├── recura-mark-512.png                      # Sygnet transparentny 512×512
│       ├── recura-mark-1024.png                     # Sygnet transparentny 1024×1024
│       ├── recura-mark-mono-white-512.png           # Sygnet biały 512×512
│       ├── recura-mark-mono-dark-512.png            # Sygnet ciemny 512×512
│       ├── recura-app-icon-512.png                  # Ikona aplikacji 512×512
│       ├── recura-app-icon-1024.png                 # Ikona aplikacji 1024×1024 (App Store / marketing)
│       ├── recura-logo-horizontal-dark-1640.png     # Logo poziome dark 1640×560
│       ├── recura-logo-horizontal-light-1640.png    # Logo poziome light 1640×560
│       ├── recura-logo-stacked-dark-1024.png        # Logo pionowe dark 1024×922
│       └── recura-logo-stacked-light-1024.png       # Logo pionowe light 1024×922
├── src/
│   └── Recura.Web/
│       ├── public/
│       │   ├── favicon.svg                          # Wektorowy favicon
│       │   ├── favicon.ico                          # Wielorozmiarowy ICO (16, 32, 48 px)
│       │   ├── favicon-16x16.png                    # Favicon 16×16 (korekta optyczna)
│       │   ├── favicon-32x32.png                    # Favicon 32×32 (korekta optyczna)
│       │   ├── favicon-64x64.png                    # Favicon 64×64
│       │   ├── apple-touch-icon.png                 # Ikona iOS 180×180 (RGB, bez alfa)
│       │   ├── pwa-192x192.png                      # Ikona PWA 192×192
│       │   ├── pwa-512x512.png                      # Ikona PWA 512×512
│       │   ├── pwa-maskable-512x512.png             # Ikona maskowalna PWA (safe zone 60%)
│       │   └── site.webmanifest                     # Manifest instalacji PWA
│       └── src/
│           └── styles/
│               └── theme.css                        # Tokeny CSS / Tailwind CSS v4
└── android/
    └── app/
        └── src/
            └── main/
                └── res/
                    ├── drawable/
                    │   ├── ic_launcher_background.xml   # Warstwa tła Adaptive Icon
                    │   ├── ic_launcher_foreground.xml   # Warstwa główna Adaptive Icon (safe zone 66dp)
                    │   └── ic_launcher_monochrome.xml   # Warstwa Material You (Android 13+)
                    ├── mipmap-anydpi-v26/
                    │   ├── ic_launcher.xml              # Adaptive Icon
                    │   └── ic_launcher_round.xml        # Adaptive Icon (round)
                    ├── mipmap-mdpi/ic_launcher.png      # Legacy 48×48
                    ├── mipmap-hdpi/ic_launcher.png      # Legacy 72×72
                    ├── mipmap-xhdpi/ic_launcher.png     # Legacy 96×96
                    ├── mipmap-xxhdpi/ic_launcher.png    # Legacy 144×144
                    └── mipmap-xxxhdpi/ic_launcher.png   # Legacy 192×192
```

---

## 5. Szybka integracja

### `src/Recura.Web/index.html`
```html
<link rel="icon" type="image/svg+xml" href="/favicon.svg" />
<link rel="icon" type="image/x-icon" href="/favicon.ico" sizes="48x48" />
<link rel="icon" type="image/png" href="/favicon-32x32.png" sizes="32x32" />
<link rel="apple-touch-icon" href="/apple-touch-icon.png" sizes="180x180" />
<link rel="manifest" href="/site.webmanifest" />
<meta name="theme-color" content="#090D16" />
```

### `README.md` (automatyczny Dark / Light Mode na GitHubie)
```html
<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./branding/svg/recura-logo-horizontal-dark.svg" />
    <source media="(prefers-color-scheme: light)" srcset="./branding/svg/recura-logo-horizontal-light.svg" />
    <img alt="Recura — Subscription Tracker" src="./branding/svg/recura-logo-horizontal-dark.svg" width="420" />
  </picture>
</p>
```
