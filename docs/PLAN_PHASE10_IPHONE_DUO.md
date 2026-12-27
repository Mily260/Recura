# PLAN_PHASE10_IPHONE_DUO.md — Adaptacja aplikacji iOS pod iPhone Duo

Plan adaptacji istniejącej aplikacji iOS ([`ios/`](../ios)) pod składany **iPhone Duo (`iPhone19,4`)** na bieżącej gałęzi `feat/ios-app`, z zachowaniem 100% prostoty (`/ponytail`), zerowych zależności zewnętrznych oraz pełnej wstecznej zgodności z klasycznym iPhonem i iOS 18–26.

---

## 1. Parametry sprzętowe iPhone Duo (z Xcode 27.3 SDK)

| Tryb | Rozdzielczość (`@3x`) | Rozmiar w punktach | Size Class | Uwagi projektowe |
| :--- | :--- | :--- | :--- | :--- |
| **Złożony (ekran zewnętrzny / Cover)** | `1398 × 2034 px` | `466 × 678 pt` | `horizontal: .compact` | Szerszy, ale o ~166 pt niższy niż klasyczny iPhone (`390 × 844 pt`) — wymagane zwarte pionowe odstępy. |
| **Rozłożony (ekran wewnętrzny / Inner)** | `2853 × 2007 px` (`nativeOrientation = 270`) | `951 × 669 pt` (poziomo) / `669 × 951 pt` (pionowo) | `horizontal: .regular` | Pionowa oś zgięcia wypada w połowie szerokości (`x ≈ 475 pt`); `resizableScene = true`; biometria przez **Touch ID**. |

---

## 2. Uzgodnione decyzje projektowe (`/grill-me` + `/ponytail`)

| Obszar | Decyzja |
| :--- | :--- |
| **Strategia adaptacji** | **Standardowe adaptacyjne SwiftUI** (`horizontalSizeClass`, `.tabViewStyle(.sidebarAdaptable)`, `NavigationSplitView`, 2-kolumnowe układy) dla trybu Złożonego i Rozłożonego. Pomijamy dedykowany tryb półzłożony Tabletop/Flex (`UIHinge` / `ArrangementView`), co utrzymuje minimalny kod i pełną kompatybilność z iOS 18–26. |
| **Główna nawigacja** | `.tabViewStyle(.sidebarAdaptable)` na istniejącym `TabView`: po złożeniu dolny pływający pasek Liquid Glass, po rozłożeniu natywny górny pływający pasek zakładek + rozwijany sidebar (zostawiając pełne `951 pt` szerokości na treść). |
| **Podział treści wokół osi zgięcia** | Wszystkie 4 główne ekrany dzielą się wzdłuż pionowej osi zgięcia z subtelną linią `1px` (`HairlineDivider`), aby żadna karta, kwota ani wykres nie przecinały zawiasu: **Pulpit** (2 kolumny), **Subskrypcje** (Master-Detail), **Kalendarz** (siatka + płatności dnia i prognoza 12 mies. obok siebie), **Ustawienia** (Master-Detail). |
| **Ciągłość stanu** | Wspólny stan wybranej subskrypcji (`selectedSubscriptionId`) oraz sekcji ustawień (`selectedSettingsDestination`) między układem `compact` i `regular` — rozłożenie lub złożenie telefonu nigdy nie zamyka otwartego widoku. |
| **Onboarding i formularze** | Wyśrodkowany kontener o maksymalnej szerokości (`maxWidth: 520`) w trybie `.regular` dla `ServerSetupView`, `AuthView`, `BiometricLockView`, `SubscriptionFormView`, `CatalogPickerView` i `ICalFeedSheet`. |
| **Design przed kodem** | Wykonano eksplorację **4 rozłożonych ekranów `951 × 669`** w Stitch: [Recura iOS Liquid Glass](https://stitch.google.com/projects/4807261326316515672) (Krok 10.0 — ukończony). |

---

## 3. Etapy wdrożenia (Vertical Slices)

### Krok 10.0 — Eksploracja makiet iPhone Duo w Stitch (UKOŃCZONY)
* Wygenerowano 4 makiety rozłożonego iPhone Duo (`951 × 669`) w projekcie [Recura iOS Liquid Glass](https://stitch.google.com/projects/4807261326316515672): Pulpit 2-kolumnowy (Jasny), Subskrypcje Master-Detail (Ciemny), Kalendarz + Prognoza 2-kolumnowy (Jasny) oraz Ustawienia Master-Detail (Jasny).

### Krok 10.1 — Orientacje, Nawigacja `.sidebarAdaptable` i Ciągłość Stanu
* Odblokowanie orientacji poziomych w [`ios/Config/Recura-Info.plist`](../ios/Config/Recura-Info.plist): dodanie `UIInterfaceOrientationLandscapeLeft` i `UIInterfaceOrientationLandscapeRight` (obok `Portrait`) oraz `UIRequiresFullScreen = false` pod `resizableScene`.
* W [`AppRootView.swift`](../ios/Recura/App/AppRootView.swift): włączenie `.tabViewStyle(.sidebarAdaptable)` na `TabView` oraz wprowadzenie wspólnego, testowalnego modelu nawigacji `AdaptiveSelectionState` przechowującego `selectedSubscriptionId` i `selectedSettingsDestination` w sposób spójny pomiędzy trybem `compact` (`NavigationStack`) a `regular` (`NavigationSplitView`).
* Dodanie helpera widoku `.recuraReadableColumn(maxWidth: 520)` oraz testów jednostkowych ciągłości stanu w `RecuraTests`.

### Krok 10.2 — Dwukolumnowy Pulpit oraz Subskrypcje Master-Detail
* **Pulpit ([`DashboardView.swift`](../ios/Recura/Features/Dashboard/DashboardView.swift)):** przy `horizontalSizeClass == .regular` układ 2 kolumn (`~48%` / `~52%`) z pionowym `HairlineDivider` wzdłuż osi zgięcia:
  * Lewa kolumna: główna kwota miesięczna/roczna (New York serif), pasek postępu `Bieżący miesiąc` oraz wykres `Podział na kategorie` (Swift Charts).
  * Prawa kolumna: `Najbliższe płatności` (`7 dni | 30 dni`) i `Ostatnie zmiany cen`.
  * Na złożonym ekranie zewnętrznym (`466 × 678 pt`) lekko zwarte pionowe odstępy (`spacing: 18` zamiast `24`), aby bez scrollowania mieścić więcej podsumowania.
* **Subskrypcje ([`SubscriptionsView.swift`](../ios/Recura/Features/Subscriptions/SubscriptionsView.swift) + `AppRootView.swift`):** na `.regular` przejście na `NavigationSplitView` z kolumną listy po lewej (`ideal: 400 pt`, podświetlenie wybranego wiersza `RecuraColors.accentSoft`) oraz otwartym `SubscriptionDetailView` po prawej (z eleganckim stanem pustym Warm Ledger, gdy nic nie wybrano).

### Krok 10.3 — Dwukolumnowy Kalendarz+Prognoza, Ustawienia Master-Detail i Formularze
* **Kalendarz i Prognoza ([`CalendarForecastView.swift`](../ios/Recura/Features/Calendar/CalendarForecastView.swift)):** przy `horizontalSizeClass == .regular` wyświetlenie obu widoków jednocześnie obok siebie (bez przełącznika segmentowego): po lewej nawigacja miesiąca i siatka dni, po prawej obciążenia wybranego dnia oraz pełny wykres słupkowy `Prognoza 12 mies.` (Swift Charts) z sumą roczną.
* **Ustawienia ([`SettingsHubView.swift`](../ios/Recura/Features/Settings/SettingsHubView.swift) + `AppRootView.swift`):** na `.regular` przejście na `NavigationSplitView` (lewa kolumna: Hub Ustawień z podświetleniem aktywnej sekcji; prawa kolumna: otwarta sekcja ustawień, domyślnie `Profil i waluta`).
* **Onboarding i arkusze:** zastosowanie `.recuraReadableColumn(maxWidth: 520)` na `ServerSetupView`, `AuthView`, `BiometricLockView` oraz poprawne zachowanie arkuszy `SubscriptionFormView`, `CatalogPickerView` i `ICalFeedSheet` w układzie poziomym.

### Krok 10.4 — Weryfikacja na Symulatorze iPhone Duo i Dokumentacja
* Uruchomienie pełnego `make check-ios` oraz testów `xcodebuild test` zarówno na klasycznym **iPhone 18 Pro**, jak i na symulatorze **`iPhone Duo` (`iPhone19,4`)**.
* Weryfikacja w Xcode na symulatorze **iPhone Duo**: przełączanie między ekranem złożonym (`466 × 678 pt`) a rozłożonym (`951 × 669 pt`) w trybie Light/Dark, ciągłość otwartej subskrypcji i sekcji ustawień, obrót ekranu oraz Touch ID.
* Aktualizacja `README.md` o informację o wsparciu adaptacyjnym dla **iPhone Duo**.
