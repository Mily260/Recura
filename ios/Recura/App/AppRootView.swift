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
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @State private var ledgerStore: LedgerStore

    init(
        user: UserProfileDTO,
        serverConfig: ServerConfig,
        apiClient: RecuraAPIClient,
        cacheStore: RecuraCacheStore,
        themeMode: Binding<ThemeMode>,
        privacyMode: Binding<Bool>,
        biometricAvailable: Bool,
        biometricLockEnabled: Binding<Bool>,
        onSignOut: @escaping () -> Void,
        onChangeServer: @escaping () -> Void
    ) {
        self.user = user
        self.serverConfig = serverConfig
        self._themeMode = themeMode
        self._privacyMode = privacyMode
        self.biometricAvailable = biometricAvailable
        self._biometricLockEnabled = biometricLockEnabled
        self.onSignOut = onSignOut
        self.onChangeServer = onChangeServer
        _ledgerStore = State(initialValue: LedgerStore(apiClient: apiClient, cacheStore: cacheStore))
    }

    var body: some View {
        AppRootView(
            user: user,
            serverConfig: serverConfig,
            ledgerStore: ledgerStore,
            themeMode: $themeMode,
            privacyMode: $privacyMode,
            biometricAvailable: biometricAvailable,
            biometricLockEnabled: $biometricLockEnabled,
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
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @State private var selectedTab: RecuraTab = .dashboard
    @State private var dashboardPath: [String] = []
    @State private var subscriptionsPath: [String] = []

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
                    .ledgerToolbar(privacyMode: $privacyMode, showAddButton: true)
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
                    .ledgerToolbar(privacyMode: $privacyMode, showAddButton: true)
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
                NavigationStack {
                    LedgerPlaceholderView(
                        titleKey: "nav_calendar",
                        bodyKey: "calendar_empty_body"
                    )
                    .ledgerToolbar(privacyMode: $privacyMode, showAddButton: false)
                }
            } label: {
                Label(RecuraTab.calendar.titleKey, systemImage: RecuraTab.calendar.systemImage)
            }

            Tab(value: RecuraTab.settings) {
                NavigationStack {
                    SettingsShellView(
                        user: user,
                        serverConfig: serverConfig,
                        themeMode: $themeMode,
                        privacyMode: $privacyMode,
                        biometricAvailable: biometricAvailable,
                        biometricLockEnabled: $biometricLockEnabled,
                        onSignOut: onSignOut,
                        onChangeServer: onChangeServer
                    )
                }
            } label: {
                Label(RecuraTab.settings.titleKey, systemImage: RecuraTab.settings.systemImage)
            }
        }
        .recuraTabBarMinimizeOnScroll()
    }
}

private extension View {
    func ledgerToolbar(privacyMode: Binding<Bool>, showAddButton: Bool) -> some View {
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

                if showAddButton {
                    // shortcut: add-subscription sheet wires in Step 9.4; disabled until CRUD lands.
                    Button {} label: {
                        Image(systemName: "plus")
                    }
                    .disabled(true)
                    .accessibilityLabel(Text("action_add_subscription"))
                }
            }
        }
    }
}

private struct LedgerPlaceholderView: View {
    let titleKey: LocalizedStringKey
    let bodyKey: LocalizedStringKey

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text(titleKey)
                    .font(RecuraTypography.screenTitle)
                    .foregroundStyle(RecuraColors.text)

                HairlineDivider()

                Text(bodyKey)
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(20)
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
    }
}

private struct SettingsShellView: View {
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    var body: some View {
        List {
            Section("settings_account_section") {
                LabeledContent("settings_signed_in_as", value: user.email)
                LabeledContent("settings_server_url_label") {
                    Text(serverConfig.baseUrl)
                        .font(RecuraTypography.monoTechnical)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_appearance_section") {
                Picker("settings_theme_label", selection: $themeMode) {
                    ForEach(ThemeMode.allCases) { mode in
                        Text(mode.localizationKey).tag(mode)
                    }
                }
                .pickerStyle(.segmented)

                Toggle("settings_privacy_mode_title", isOn: $privacyMode)
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_security_section") {
                if biometricAvailable {
                    Toggle(isOn: $biometricLockEnabled) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("settings_biometric_lock_title")
                            Text("settings_biometric_lock_subtitle")
                                .font(.caption)
                                .foregroundStyle(RecuraColors.textSecondary)
                        }
                    }
                } else {
                    Text("settings_biometric_unavailable")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
            }
            .listRowBackground(RecuraColors.surface)

            Section {
                Button("action_change_server", action: onChangeServer)
                Button("action_sign_out", role: .destructive, action: onSignOut)
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("nav_settings")
    }
}
