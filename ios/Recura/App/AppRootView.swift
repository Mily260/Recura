import SwiftUI

enum RecuraTab: String, CaseIterable, Identifiable, Hashable {
    case dashboard
    case subscriptions
    case calendar
    case reports
    case settings

    var id: String { rawValue }

    var titleKey: LocalizedStringKey {
        switch self {
        case .dashboard: "nav_dashboard"
        case .subscriptions: "nav_subscriptions"
        case .calendar: "nav_calendar"
        case .reports: "nav_reports"
        case .settings: "nav_settings"
        }
    }

    var systemImage: String {
        switch self {
        case .dashboard: "chart.bar.doc.horizontal"
        case .subscriptions: "rectangle.stack"
        case .calendar: "calendar"
        case .reports: "chart.pie"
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
    @Binding var deepLinkedSubscriptionId: String?
    let onUserUpdated: (UserProfileDTO) -> Void
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    private let cacheStore: RecuraCacheStore
    @State private var ledgerStore: LedgerStore
    @State private var calendarStore: CalendarStore
    @State private var analyticsStore: AnalyticsStore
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
        deepLinkedSubscriptionId: Binding<String?>,
        onUserUpdated: @escaping (UserProfileDTO) -> Void,
        onSignOut: @escaping () -> Void,
        onChangeServer: @escaping () -> Void
    ) {
        self.user = user
        self.serverConfig = serverConfig
        self.cacheStore = cacheStore
        self._themeMode = themeMode
        self._privacyMode = privacyMode
        self.biometricAvailable = biometricAvailable
        self._biometricLockEnabled = biometricLockEnabled
        self._localRemindersEnabled = localRemindersEnabled
        self._deepLinkedSubscriptionId = deepLinkedSubscriptionId
        self.onUserUpdated = onUserUpdated
        self.onSignOut = onSignOut
        self.onChangeServer = onChangeServer
        let ledger = LedgerStore(apiClient: apiClient, cacheStore: cacheStore)
        _ledgerStore = State(initialValue: ledger)
        _calendarStore = State(initialValue: CalendarStore(apiClient: apiClient, cacheStore: cacheStore))
        _analyticsStore = State(initialValue: AnalyticsStore(apiClient: apiClient, cacheStore: cacheStore))
        _settingsStore = State(initialValue: SettingsStore(apiClient: apiClient, ledgerStore: ledger))
    }

    var body: some View {
        AppRootView(
            user: user,
            serverConfig: serverConfig,
            ledgerStore: ledgerStore,
            calendarStore: calendarStore,
            analyticsStore: analyticsStore,
            settingsStore: settingsStore,
            themeMode: $themeMode,
            privacyMode: $privacyMode,
            biometricAvailable: biometricAvailable,
            biometricLockEnabled: $biometricLockEnabled,
            localRemindersEnabled: $localRemindersEnabled,
            deepLinkedSubscriptionId: $deepLinkedSubscriptionId,
            onUserUpdated: onUserUpdated,
            onSignOut: onSignOut,
            onChangeServer: onChangeServer
        )
        .task {
            await ledgerStore.loadInitialIfNeeded()
            syncWidgetAndReminders()
        }
        .onChange(of: ledgerStore.lastSyncedAt) { _, _ in
            syncWidgetAndReminders()
        }
        .onChange(of: privacyMode) { _, _ in
            ledgerStore.publishWidgetSnapshot(privacyMode: privacyMode || biometricLockEnabled)
        }
        .onChange(of: biometricLockEnabled) { _, _ in
            ledgerStore.publishWidgetSnapshot(privacyMode: privacyMode || biometricLockEnabled)
        }
        .onChange(of: localRemindersEnabled) { _, _ in
            syncWidgetAndReminders()
        }
        .onChange(of: user.notifyTimeLocal) { _, _ in
            syncWidgetAndReminders()
        }
    }

    private func syncWidgetAndReminders() {
        ledgerStore.publishWidgetSnapshot(privacyMode: privacyMode || biometricLockEnabled)
        let enabled = localRemindersEnabled
        let notifyTime = user.notifyTimeLocal
        let subs = ledgerStore.subscriptions
        let methods = ledgerStore.paymentMethods
        let cache = cacheStore
        Task {
            await LocalReminderManager.syncReminders(
                enabled: enabled,
                notifyTimeLocal: notifyTime,
                subscriptions: subs,
                paymentMethods: methods,
                cacheStore: cache
            )
        }
    }
}

struct AppRootView: View {
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    let ledgerStore: LedgerStore
    let calendarStore: CalendarStore
    let analyticsStore: AnalyticsStore
    let settingsStore: SettingsStore
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    @Binding var localRemindersEnabled: Bool
    @Binding var deepLinkedSubscriptionId: String?
    let onUserUpdated: (UserProfileDTO) -> Void
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @State private var selectedTab: RecuraTab = .dashboard
    @State private var dashboardPath: [String] = []
    @State private var calendarPath: [String] = []
    @State private var reportsPath: [String] = []
    @State private var adaptiveNav = AdaptiveNavigationState()
    @State private var showCreateSubscription = false

    private var isRegularWidth: Bool {
        horizontalSizeClass == .regular
    }

    var body: some View {
        TabView(selection: $selectedTab) {
            Tab(value: RecuraTab.dashboard) {
                NavigationStack(path: $dashboardPath) {
                    DashboardView(
                        store: ledgerStore,
                        baseCurrencyFallback: user.baseCurrency,
                        privacyMode: privacyMode,
                        onOpenSubscription: { id in dashboardPath.append(id) },
                        onOpenUnderReview: {
                            ledgerStore.resetFilters()
                            ledgerStore.criteria.underReviewOnly = true
                            selectedTab = .subscriptions
                        }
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
                subscriptionsTabContent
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

            Tab(value: RecuraTab.reports) {
                NavigationStack(path: $reportsPath) {
                    AnalyticsView(
                        store: analyticsStore,
                        baseCurrencyFallback: user.baseCurrency,
                        privacyMode: privacyMode,
                        onOpenSubscription: { id in reportsPath.append(id) }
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
                Label(RecuraTab.reports.titleKey, systemImage: RecuraTab.reports.systemImage)
            }

            Tab(value: RecuraTab.settings) {
                settingsTabContent
            } label: {
                Label(RecuraTab.settings.titleKey, systemImage: RecuraTab.settings.systemImage)
            }
        }
        .tabViewStyle(.sidebarAdaptable)
        .recuraTabBarMinimizeOnScroll()
        .sheet(isPresented: $showCreateSubscription) {
            SubscriptionFormView(
                store: ledgerStore,
                defaultCurrency: user.baseCurrency,
                editing: nil
            )
        }
        .onAppear {
            adaptiveNav.syncForSizeClassChange(isRegular: isRegularWidth)
            consumePendingDeepLinkIfAny()
        }
        .onChange(of: horizontalSizeClass) { _, newValue in
            adaptiveNav.syncForSizeClassChange(isRegular: newValue == .regular)
        }
        .onChange(of: adaptiveNav.subscriptionsPath) { _, newPath in
            if !isRegularWidth {
                adaptiveNav.selectedSubscriptionId = newPath.last
            }
        }
        .onChange(of: adaptiveNav.settingsPath) { _, newPath in
            if !isRegularWidth {
                adaptiveNav.selectedSettingsDestination = newPath.last
                adaptiveNav.hasExplicitSettingsSelection = !newPath.isEmpty
            }
        }
        .onChange(of: deepLinkedSubscriptionId) { _, _ in
            consumePendingDeepLinkIfAny()
        }
    }

    private func consumePendingDeepLinkIfAny() {
        guard let subId = deepLinkedSubscriptionId else { return }
        if isRegularWidth {
            selectedTab = .subscriptions
            adaptiveNav.selectSubscription(subId, isRegular: true)
        } else {
            selectedTab = .dashboard
            dashboardPath = [subId]
        }
        deepLinkedSubscriptionId = nil
    }

    @ViewBuilder
    private var subscriptionsTabContent: some View {
        if isRegularWidth {
            HStack(spacing: 0) {
                NavigationStack {
                    SubscriptionsView(
                        store: ledgerStore,
                        privacyMode: privacyMode,
                        selectedSubscriptionId: adaptiveNav.selectedSubscriptionId,
                        onOpenSubscription: { id in adaptiveNav.selectSubscription(id, isRegular: true) },
                        onSubscriptionDeleted: { id in adaptiveNav.handleSubscriptionDeleted(id) }
                    )
                    .ledgerToolbar(
                        privacyMode: $privacyMode,
                        onAddSubscription: { showCreateSubscription = true }
                    )
                }
                .frame(width: 400)

                VerticalHairlineDivider()

                NavigationStack {
                    if let subId = adaptiveNav.selectedSubscriptionId,
                       ledgerStore.subscription(byId: subId) != nil {
                        SubscriptionDetailView(
                            subscriptionId: subId,
                            store: ledgerStore,
                            privacyMode: privacyMode,
                            onDeleted: { adaptiveNav.handleSubscriptionDeleted(subId) }
                        )
                        .id(subId)
                    } else {
                        ContentUnavailableView(
                            "detail_select_subscription_title",
                            systemImage: "rectangle.stack",
                            description: Text("detail_select_subscription_body")
                        )
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(RecuraColors.background.ignoresSafeArea())
                    }
                }
                .frame(maxWidth: .infinity)
            }
            .background(RecuraColors.background.ignoresSafeArea())
        } else {
            NavigationStack(path: $adaptiveNav.subscriptionsPath) {
                SubscriptionsView(
                    store: ledgerStore,
                    privacyMode: privacyMode,
                    onOpenSubscription: { id in adaptiveNav.selectSubscription(id, isRegular: false) },
                    onSubscriptionDeleted: { id in adaptiveNav.handleSubscriptionDeleted(id) }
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
        }
    }

    @ViewBuilder
    private var settingsTabContent: some View {
        if isRegularWidth {
            let activeDestination = adaptiveNav.selectedSettingsDestination ?? .profile
            HStack(spacing: 0) {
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
                        isSplitLayout: true,
                        selectedDestination: activeDestination,
                        onSelectDestination: { dest in adaptiveNav.selectSettings(dest, isRegular: true) },
                        onUserUpdated: onUserUpdated,
                        onSignOut: onSignOut,
                        onChangeServer: onChangeServer
                    )
                }
                .frame(width: 370)

                VerticalHairlineDivider()

                NavigationStack {
                    SettingsDetailRouterView(
                        destination: activeDestination,
                        user: user,
                        serverConfig: serverConfig,
                        ledgerStore: ledgerStore,
                        settingsStore: settingsStore,
                        privacyMode: privacyMode,
                        onUserUpdated: onUserUpdated
                    )
                    .id(activeDestination)
                }
                .frame(maxWidth: .infinity)
            }
            .background(RecuraColors.background.ignoresSafeArea())
        } else {
            NavigationStack(path: $adaptiveNav.settingsPath) {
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
                .navigationDestination(for: SettingsDestination.self) { destination in
                    SettingsDetailRouterView(
                        destination: destination,
                        user: user,
                        serverConfig: serverConfig,
                        ledgerStore: ledgerStore,
                        settingsStore: settingsStore,
                        privacyMode: privacyMode,
                        onUserUpdated: onUserUpdated
                    )
                }
            }
        }
    }
}

private extension View {
    func ledgerToolbar(privacyMode: Binding<Bool>, onAddSubscription: (() -> Void)?) -> some View {
        toolbar {
            RecuraBrandToolbarItem()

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
