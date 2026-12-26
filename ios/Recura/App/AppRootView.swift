import SwiftUI

enum RecuraTab: String, CaseIterable, Identifiable, Hashable {
    case dashboard
    case subscriptions
    case calendar
    case settings

    var id: String { rawValue }

    var titleKey: LocalizedStringKey {
        switch self {
        case .dashboard: "nav_dashboard"
        case .subscriptions: "nav_subscriptions"
        case .calendar: "nav_calendar"
        case .settings: "nav_settings"
        }
    }

    var systemImage: String {
        switch self {
        case .dashboard: "chart.bar.doc.horizontal"
        case .subscriptions: "rectangle.stack"
        case .calendar: "calendar"
        case .settings: "gearshape"
        }
    }
}

struct AuthenticatedRootHost: View {
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    @Binding var localRemindersEnabled: Bool
    let onUserUpdated: (UserProfileDTO) -> Void
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @State private var ledgerStore: LedgerStore
    @State private var calendarStore: CalendarStore
    @State private var settingsStore: SettingsStore

    init(
        user: UserProfileDTO,
        serverConfig: ServerConfig,
        apiClient: RecuraAPIClient,
        cacheStore: RecuraCacheStore,
        themeMode: Binding<ThemeMode>,
        privacyMode: Binding<Bool>,
        biometricAvailable: Bool,
        biometricLockEnabled: Binding<Bool>,
        localRemindersEnabled: Binding<Bool>,
        onUserUpdated: @escaping (UserProfileDTO) -> Void,
        onSignOut: @escaping () -> Void,
        onChangeServer: @escaping () -> Void
    ) {
        self.user = user
        self.serverConfig = serverConfig
        self._themeMode = themeMode
        self._privacyMode = privacyMode
        self.biometricAvailable = biometricAvailable
        self._biometricLockEnabled = biometricLockEnabled
        self._localRemindersEnabled = localRemindersEnabled
        self.onUserUpdated = onUserUpdated
        self.onSignOut = onSignOut
        self.onChangeServer = onChangeServer
        let ledger = LedgerStore(apiClient: apiClient, cacheStore: cacheStore)
        _ledgerStore = State(initialValue: ledger)
        _calendarStore = State(initialValue: CalendarStore(apiClient: apiClient, cacheStore: cacheStore))
        _settingsStore = State(initialValue: SettingsStore(apiClient: apiClient, ledgerStore: ledger))
    }

    var body: some View {
        AppRootView(
            user: user,
            serverConfig: serverConfig,
            ledgerStore: ledgerStore,
            calendarStore: calendarStore,
            settingsStore: settingsStore,
            themeMode: $themeMode,
            privacyMode: $privacyMode,
            biometricAvailable: biometricAvailable,
            biometricLockEnabled: $biometricLockEnabled,
            localRemindersEnabled: $localRemindersEnabled,
            onUserUpdated: onUserUpdated,
            onSignOut: onSignOut,
            onChangeServer: onChangeServer
        )
        .task {
            await ledgerStore.loadInitialIfNeeded()
        }
    }
}

struct AppRootView: View {
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    let ledgerStore: LedgerStore
    let calendarStore: CalendarStore
    let settingsStore: SettingsStore
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    @Binding var localRemindersEnabled: Bool
    let onUserUpdated: (UserProfileDTO) -> Void
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @State private var selectedTab: RecuraTab = .dashboard
    @State private var dashboardPath: [String] = []
    @State private var subscriptionsPath: [String] = []
    @State private var calendarPath: [String] = []
    @State private var showCreateSubscription = false

    var body: some View {
        TabView(selection: $selectedTab) {
            Tab(value: RecuraTab.dashboard) {
                NavigationStack(path: $dashboardPath) {
                    DashboardView(
                        store: ledgerStore,
                        baseCurrencyFallback: user.baseCurrency,
                        privacyMode: privacyMode,
                        onOpenSubscription: { id in dashboardPath.append(id) }
                    )
                    .ledgerToolbar(
                        privacyMode: $privacyMode,
                        onAddSubscription: { showCreateSubscription = true }
                    )
                    .navigationDestination(for: String.self) { subId in
                        SubscriptionDetailView(
                            subscriptionId: subId,
                            store: ledgerStore,
                            privacyMode: privacyMode
                        )
                    }
                }
            } label: {
                Label(RecuraTab.dashboard.titleKey, systemImage: RecuraTab.dashboard.systemImage)
            }

            Tab(value: RecuraTab.subscriptions) {
                NavigationStack(path: $subscriptionsPath) {
                    SubscriptionsView(
                        store: ledgerStore,
                        privacyMode: privacyMode,
                        onOpenSubscription: { id in subscriptionsPath.append(id) }
                    )
                    .ledgerToolbar(
                        privacyMode: $privacyMode,
                        onAddSubscription: { showCreateSubscription = true }
                    )
                    .navigationDestination(for: String.self) { subId in
                        SubscriptionDetailView(
                            subscriptionId: subId,
                            store: ledgerStore,
                            privacyMode: privacyMode
                        )
                    }
                }
            } label: {
                Label(RecuraTab.subscriptions.titleKey, systemImage: RecuraTab.subscriptions.systemImage)
            }

            Tab(value: RecuraTab.calendar) {
                NavigationStack(path: $calendarPath) {
                    CalendarForecastView(
                        store: calendarStore,
                        baseCurrencyFallback: user.baseCurrency,
                        serverBaseUrl: serverConfig.baseUrl,
                        privacyMode: privacyMode,
                        onOpenSubscription: { id in calendarPath.append(id) }
                    )
                    .ledgerToolbar(privacyMode: $privacyMode, onAddSubscription: nil)
                    .navigationDestination(for: String.self) { subId in
                        SubscriptionDetailView(
                            subscriptionId: subId,
                            store: ledgerStore,
                            privacyMode: privacyMode
                        )
                    }
                }
            } label: {
                Label(RecuraTab.calendar.titleKey, systemImage: RecuraTab.calendar.systemImage)
            }

            Tab(value: RecuraTab.settings) {
                NavigationStack {
                    SettingsHubView(
                        user: user,
                        serverConfig: serverConfig,
                        ledgerStore: ledgerStore,
                        settingsStore: settingsStore,
                        themeMode: $themeMode,
                        privacyMode: $privacyMode,
                        biometricAvailable: biometricAvailable,
                        biometricLockEnabled: $biometricLockEnabled,
                        localRemindersEnabled: $localRemindersEnabled,
                        onUserUpdated: onUserUpdated,
                        onSignOut: onSignOut,
                        onChangeServer: onChangeServer
                    )
                }
            } label: {
                Label(RecuraTab.settings.titleKey, systemImage: RecuraTab.settings.systemImage)
            }
        }
        .recuraTabBarMinimizeOnScroll()
        .sheet(isPresented: $showCreateSubscription) {
            SubscriptionFormView(
                store: ledgerStore,
                defaultCurrency: user.baseCurrency,
                editing: nil
            )
        }
    }
}

private extension View {
    func ledgerToolbar(privacyMode: Binding<Bool>, onAddSubscription: (() -> Void)?) -> some View {
        toolbar {
            ToolbarItem(placement: .topBarLeading) {
                HStack(spacing: 8) {
                    RecuraMonogramBadge(size: 26)
                    Text("app_name")
                        .font(RecuraTypography.brandTitle)
                        .foregroundStyle(RecuraColors.text)
                }
            }

            ToolbarItemGroup(placement: .topBarTrailing) {
                Button {
                    privacyMode.wrappedValue.toggle()
                } label: {
                    Image(systemName: privacyMode.wrappedValue ? "eye.slash" : "eye")
                }
                .accessibilityLabel(
                    Text(privacyMode.wrappedValue ? "action_privacy_mode_show" : "action_privacy_mode_hide")
                )

                if let onAddSubscription {
                    Button(action: onAddSubscription) {
                        Image(systemName: "plus")
                    }
                    .accessibilityLabel(Text("action_add_subscription"))
                }
            }
        }
    }
}
